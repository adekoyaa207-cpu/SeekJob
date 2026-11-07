using System.Net;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SeekJob.Data;
using SeekJob.Models;

namespace SeekJob.Services;

public class NotificationService
{
    public const string OptOutPurpose = "seekjob.nudge.optout";

    private static readonly TimeSpan MinGap = TimeSpan.FromHours(6);
    private const int MaxPushesPerRun = 300;
    private const int DigestMinJobs = 3;      // send "fresh jobs" only if at least this many went live in 24h
    private const int DailyEmailCap = 30;     // keeps Resend's 100/day free quota free for verification emails

    private readonly ApplicationDbContext _db;
    private readonly PushService _push;
    private readonly IAppEmailSender _email;
    private readonly PushOptions _opt;
    private readonly IDataProtector _optOut;
    private readonly ILogger<NotificationService> _log;

    public NotificationService(ApplicationDbContext db, PushService push, IAppEmailSender email,
        IOptions<PushOptions> opt, IDataProtectionProvider dp, ILogger<NotificationService> log)
    {
        _db = db;
        _push = push;
        _email = email;
        _opt = opt.Value;
        _optOut = dp.CreateProtector(OptOutPurpose);
        _log = log;
    }

    // Nigeria is UTC+1 all year. Send between 07:00 and 21:00 local time only.
    private static bool InSendWindow(DateTime utcNow)
    {
        var hour = (utcNow.Hour + 1) % 24;
        return hour >= 7 && hour < 21;
    }

    private sealed class Outgoing
    {
        public PushDevice Device = null!;
        public PushInterest? Interest;
        public bool IsDigest;
        public string Title = "", Body = "", Url = "", Tag = "";
        public PushResult Result;
    }

    private async Task<int> SendBatchAsync(List<Outgoing> batch, DateTime now)
    {
        await Parallel.ForEachAsync(batch, new ParallelOptions { MaxDegreeOfParallelism = 8 }, async (o, ct) =>
        {
            o.Result = await _push.SendAsync(o.Device.Endpoint, o.Device.P256dh, o.Device.Auth,
                o.Title, o.Body, o.Url, o.Tag);
        });

        var sent = 0;
        foreach (var o in batch)
        {
            if (o.Result == PushResult.Gone) { _db.PushDevices.Remove(o.Device); continue; }
            if (o.Result != PushResult.Sent) continue;

            sent++;
            o.Device.LastPushAt = now;
            if (o.IsDigest) o.Device.LastDigestAt = now;
            if (o.Interest != null) o.Interest.RemindedAt = now;
        }

        await _db.SaveChangesAsync();
        return sent;
    }

    // ---------- 1) "JobifyX posted a new job" (called when an admin approves a listing) ----------
    public async Task NotifyNewListingAsync(int listingId)
    {
        var now = DateTime.UtcNow;
        if (!_push.Configured || !InSendWindow(now)) return;

        var listing = await _db.Listings.AsNoTracking()
            .Include(l => l.EmployerProfile)
            .FirstOrDefaultAsync(l => l.Id == listingId && l.Status == ListingStatus.Published);
        if (listing == null) return;

        var gapCutoff = now - MinGap;
        var employerId = listing.EmployerProfileId;

        var devices = await _db.PushDevices
            .Where(d => (d.LastPushAt == null || d.LastPushAt < gapCutoff)
                        && d.Interests.Any(i => i.EmployerProfileId == employerId && i.ListingId != listingId))
            .Take(MaxPushesPerRun)
            .ToListAsync();

        var company = listing.EmployerProfile.CompanyName;
        var outgoing = devices.Select(d => new Outgoing
        {
            Device = d,
            Title = company + " posted a new job",
            Body = listing.Title,
            Url = "/job/" + listing.Slug,
            Tag = "new-" + listing.Id
        }).ToList();

        await SendBatchAsync(outgoing, now);
    }

    // ---------- Scheduled work (called by the cron endpoint) ----------
    public async Task<Dictionary<string, int>> RunScheduledAsync(bool force = false)
    {
        var now = DateTime.UtcNow;
        var result = new Dictionary<string, int>
        {
            ["cleaned"] = 0,
            ["reminders"] = 0,
            ["digests"] = 0,
            ["employerEmails"] = 0
        };

        result["cleaned"] = await _db.PushInterests.Where(i => i.CreatedAt < now.AddDays(-60)).ExecuteDeleteAsync();

        if (!force && !InSendWindow(now)) return result;

        if (_push.Configured)
        {
            result["reminders"] = await SendRemindersAsync(now);
            result["digests"] = await SendDigestAsync(now);
        }
        result["employerEmails"] = await SendEmployerEmailsAsync(now);
        return result;
    }

    // ---------- 2) "You saved / viewed this job recently" ----------
    private async Task<int> SendRemindersAsync(DateTime now)
    {
        var gapCutoff = now - MinGap;
        var savedCutoff = now.AddHours(-48);
        var viewedCutoff = now.AddHours(-24);
        var staleCutoff = now.AddDays(-14);

        var due = await _db.PushInterests
            .Include(i => i.PushDevice)
            .Where(i => i.RemindedAt == null && i.CreatedAt > staleCutoff
                        && (i.PushDevice.LastPushAt == null || i.PushDevice.LastPushAt < gapCutoff)
                        && ((i.Kind == InterestKind.Saved && i.CreatedAt <= savedCutoff)
                            || (i.Kind == InterestKind.Viewed && i.CreatedAt <= viewedCutoff)))
            .OrderBy(i => i.Kind).ThenByDescending(i => i.CreatedAt)   // saved reminders first
            .Take(1000)
            .ToListAsync();
        if (due.Count == 0) return 0;

        var listingIds = due.Select(i => i.ListingId).Distinct().ToList();
        var live = await _db.Listings.AsNoTracking()
            .Where(l => listingIds.Contains(l.Id) && l.Status == ListingStatus.Published
                        && (l.ExpiresAt == null || l.ExpiresAt > now))
            .Select(l => new { l.Id, l.Title, l.Slug })
            .ToDictionaryAsync(l => l.Id);

        var outgoing = new List<Outgoing>();
        var picked = new HashSet<int>();   // one reminder per device per run

        foreach (var i in due)
        {
            if (!live.TryGetValue(i.ListingId, out var l)) { i.RemindedAt = now; continue; }   // closed or expired: retire it
            if (outgoing.Count >= MaxPushesPerRun || !picked.Add(i.PushDeviceId)) continue;

            var saved = i.Kind == InterestKind.Saved;
            outgoing.Add(new Outgoing
            {
                Device = i.PushDevice,
                Interest = i,
                Title = saved ? "You saved a job recently" : "Still interested?",
                Body = saved ? $"{l.Title} is still open. Apply before it closes."
                             : $"You looked at {l.Title} recently. It's still open.",
                Url = "/job/" + l.Slug,
                Tag = "remind-" + l.Id
            });
        }

        // If a device both saved and viewed the same job, don't remind twice.
        foreach (var o in outgoing)
            foreach (var sib in due.Where(x => x != o.Interest && x.PushDeviceId == o.Device.Id && x.ListingId == o.Interest!.ListingId))
                sib.RemindedAt = now;

        return await SendBatchAsync(outgoing, now);
    }

    // ---------- 3) "Fresh jobs are now live" ----------
    private async Task<int> SendDigestAsync(DateTime now)
    {
        var newJobs = await _db.Listings.CountAsync(l => l.Status == ListingStatus.Published
            && l.PublishedAt > now.AddHours(-24) && (l.ExpiresAt == null || l.ExpiresAt > now));
        if (newJobs < DigestMinJobs) return 0;

        var gapCutoff = now - MinGap;
        var devices = await _db.PushDevices
            .Where(d => (d.LastPushAt == null || d.LastPushAt < gapCutoff)
                        && (d.LastDigestAt == null || d.LastDigestAt < now.AddHours(-22))
                        && d.CreatedAt < now.AddHours(-12))
            .Take(MaxPushesPerRun)
            .ToListAsync();

        var outgoing = devices.Select(d => new Outgoing
        {
            Device = d,
            IsDigest = true,
            Title = "Fresh jobs are now live",
            Body = $"{newJobs} new jobs were just added. Check them out.",
            Url = "/jobs?sort=newest",
            Tag = "digest"
        }).ToList();

        return await SendBatchAsync(outgoing, now);
    }

    // ---------- 4) Employer emails ----------
    private string Abs(string path) => _opt.BaseUrl.TrimEnd('/') + path;

    private string Wrap(string heading, string bodyHtml, string cta, string ctaUrl, string userId)
    {
        var unsub = Abs("/notify/unsubscribe?t=" + Uri.EscapeDataString(_optOut.Protect(userId)));
        return $@"
<div style='font-family:Arial,sans-serif;max-width:480px;margin:auto;padding:24px'>
  <h2 style='margin-top:0'>{heading}</h2>
  {bodyHtml}
  <p style='margin:24px 0'><a href='{ctaUrl}' style='background:#0d6efd;color:#ffffff;padding:12px 24px;text-decoration:none;border-radius:6px;display:inline-block'>{cta}</a></p>
  <p style='color:#777;font-size:12px'>You get this because you have an employer account on SeekJob. <a href='{unsub}'>Stop these reminders</a></p>
</div>";
    }

    private async Task<int> SendEmployerEmailsAsync(DateTime now)
    {
        var sentToday = await _db.EmployerNudges.CountAsync(n => n.SentAt >= now.Date);
        var room = DailyEmailCap - sentToday;
        if (room <= 0) return 0;

        var sent = 0;

        // A) A listing passed 100 views (once per listing)
        var hot = await (from l in _db.Listings
                         join e in _db.EmployerProfiles on l.EmployerProfileId equals e.Id
                         join u in _db.Users on e.UserId equals u.Id
                         where l.Status == ListingStatus.Published && l.ViewCount >= 100
                               && u.EmailConfirmed && u.Email != null
                               && !_db.EmployerNudges.Any(n => n.Kind == NudgeKinds.Views100 && n.ListingId == l.Id)
                               && !_db.NudgeOptOuts.Any(o => o.UserId == e.UserId)
                         select new
                         {
                             ListingId = l.Id,
                             l.Title,
                             l.Slug,
                             l.ViewCount,
                             EmployerId = e.Id,
                             e.UserId,
                             u.Email
                         }).Take(room).ToListAsync();

        foreach (var h in hot)
        {
            var title = WebUtility.HtmlEncode(h.Title);
            var html = Wrap("Your job passed 100 views",
                $"<p><strong>{title}</strong> has been viewed {h.ViewCount:N0} times on SeekJob.</p>",
                "View your listing", Abs("/job/" + h.Slug), h.UserId);

            if (await _email.SendAsync(h.Email!, "Your job passed 100 views on SeekJob", html))
            {
                _db.EmployerNudges.Add(new EmployerNudge
                {
                    EmployerProfileId = h.EmployerId,
                    Kind = NudgeKinds.Views100,
                    ListingId = h.ListingId
                });
                sent++;
            }
        }
        await _db.SaveChangesAsync();

        room -= sent;
        if (room <= 0) return sent;

        // B) No new listing in 7 days (at most one email per employer per week)
        var weekAgo = now.AddDays(-7);
        var idle = await (from e in _db.EmployerProfiles
                          join u in _db.Users on e.UserId equals u.Id
                          where u.EmailConfirmed && u.Email != null
                                && e.CreatedAt <= now.AddDays(-3)
                                && !_db.Listings.Any(l => l.EmployerProfileId == e.Id && l.CreatedAt > weekAgo)
                                && !_db.EmployerNudges.Any(n => n.EmployerProfileId == e.Id
                                                                && n.Kind == NudgeKinds.Inactive && n.SentAt > weekAgo)
                                && !_db.NudgeOptOuts.Any(o => o.UserId == e.UserId)
                          select new { EmployerId = e.Id, e.UserId, e.CompanyName, u.Email })
                         .Take(room).ToListAsync();

        foreach (var x in idle)
        {
            var company = WebUtility.HtmlEncode(x.CompanyName);
            var html = Wrap("Job seekers are waiting",
                $"<p>Hi {company},</p><p>You haven't posted a job on SeekJob in the last 7 days. Job seekers are browsing every day. Post a job to put your openings in front of them.</p>",
                "Post a job", Abs("/employer/post"), x.UserId);

            if (await _email.SendAsync(x.Email!, "Job seekers are waiting on SeekJob", html))
            {
                _db.EmployerNudges.Add(new EmployerNudge
                {
                    EmployerProfileId = x.EmployerId,
                    Kind = NudgeKinds.Inactive
                });
                sent++;
            }
        }
        await _db.SaveChangesAsync();
        return sent;
    }
}