using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SeekJob.Data;
using SeekJob.Models;
using SeekJob.Services;
using WebPush;

namespace SeekJob.Controllers;

public record KeysDto(string? P256dh, string? Auth);
public record SubscribeDto(string? Endpoint, KeysDto? Keys);
public record ActivityDto(string? Endpoint, int ListingId, string? Kind);

public class NotifyController : Controller
{
    private static readonly SemaphoreSlim Gate = new(1, 1);

    // Only real browser push services are accepted, so nobody can make the server call random URLs.
    private static readonly string[] AllowedHosts =
    {
        "fcm.googleapis.com", "push.services.mozilla.com", "web.push.apple.com", "notify.windows.com"
    };

    private readonly ApplicationDbContext _db;
    private readonly PushService _push;
    private readonly PushOptions _opt;
    private readonly IServiceScopeFactory _scopes;
    private readonly IDataProtector _protector;
    private readonly ILogger<NotifyController> _log;

    public NotifyController(ApplicationDbContext db, PushService push, IOptions<PushOptions> opt,
        IServiceScopeFactory scopes, IDataProtectionProvider dp, ILogger<NotifyController> log)
    {
        _db = db;
        _push = push;
        _opt = opt.Value;
        _scopes = scopes;
        _protector = dp.CreateProtector(NotificationService.OptOutPurpose);
        _log = log;
    }

    private static bool ValidEndpoint(string? e)
    {
        if (string.IsNullOrWhiteSpace(e) || e.Length > 1000) return false;
        if (!Uri.TryCreate(e, UriKind.Absolute, out var u) || u.Scheme != Uri.UriSchemeHttps) return false;
        return AllowedHosts.Any(h => u.Host == h || u.Host.EndsWith("." + h));
    }

    [HttpGet("push/key")]
    public IActionResult Key() =>
        _push.Configured ? Content(_push.PublicKey, "text/plain") : NotFound();

    [HttpPost("push/subscribe"), EnableRateLimiting("push")]
    public async Task<IActionResult> Subscribe([FromBody] SubscribeDto dto)
    {
        var p256dh = dto.Keys?.P256dh;
        var auth = dto.Keys?.Auth;
        if (!ValidEndpoint(dto.Endpoint) || string.IsNullOrWhiteSpace(p256dh) || string.IsNullOrWhiteSpace(auth)
            || p256dh.Length > 200 || auth.Length > 100)
            return BadRequest();

        var d = await _db.PushDevices.FirstOrDefaultAsync(x => x.Endpoint == dto.Endpoint);
        if (d == null)
        {
            _db.PushDevices.Add(new PushDevice { Endpoint = dto.Endpoint!, P256dh = p256dh, Auth = auth });
        }
        else
        {
            d.P256dh = p256dh;
            d.Auth = auth;
        }

        try { await _db.SaveChangesAsync(); }
        catch (DbUpdateException) { /* two tabs subscribed at once; the other one won */ }
        return Ok();
    }

    [HttpPost("push/activity"), EnableRateLimiting("push")]
    public async Task<IActionResult> Activity([FromBody] ActivityDto dto)
    {
        if (!ValidEndpoint(dto.Endpoint) || dto.ListingId <= 0) return BadRequest();

        InterestKind? kind = dto.Kind switch
        {
            "save" or "unsave" => InterestKind.Saved,
            "view" => InterestKind.Viewed,
            _ => null
        };
        if (kind == null) return BadRequest();

        var device = await _db.PushDevices.FirstOrDefaultAsync(x => x.Endpoint == dto.Endpoint);
        if (device == null) return NotFound();

        if (dto.Kind == "unsave")
        {
            await _db.PushInterests
                .Where(i => i.PushDeviceId == device.Id && i.ListingId == dto.ListingId && i.Kind == InterestKind.Saved)
                .ExecuteDeleteAsync();
            return Ok();
        }

        var listing = await _db.Listings.AsNoTracking()
            .Where(l => l.Id == dto.ListingId && l.Status == ListingStatus.Published)
            .Select(l => new { l.Id, l.EmployerProfileId })
            .FirstOrDefaultAsync();
        if (listing == null) return NotFound();

        var exists = await _db.PushInterests.AnyAsync(i =>
            i.PushDeviceId == device.Id && i.ListingId == listing.Id && i.Kind == kind);
        if (!exists)
        {
            _db.PushInterests.Add(new PushInterest
            {
                PushDeviceId = device.Id,
                ListingId = listing.Id,
                EmployerProfileId = listing.EmployerProfileId,
                Kind = kind.Value
            });
            try { await _db.SaveChangesAsync(); }
            catch (DbUpdateException) { }
        }
        return Ok();
    }

    // Called by the external cron pinger. ?force=true skips the 7am-9pm window (for testing).
    [HttpGet("notify/run")]
    public async Task<IActionResult> Run(string? key, bool force = false)
    {
        var expected = _opt.CronKey;
        if (string.IsNullOrEmpty(expected) || string.IsNullOrEmpty(key) ||
            !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(key), Encoding.UTF8.GetBytes(expected)))
            return NotFound();

        if (!await Gate.WaitAsync(0)) return Content("busy");

        _ = Task.Run(async () =>
        {
            try
            {
                using var scope = _scopes.CreateScope();
                var svc = scope.ServiceProvider.GetRequiredService<NotificationService>();
                var r = await svc.RunScheduledAsync(force);
                _log.LogInformation("Notify run: {Result}", string.Join(", ", r.Select(kv => kv.Key + "=" + kv.Value)));
            }
            catch (Exception ex)
            {
                _log.LogError(ex, "Scheduled notifications failed");
            }
            finally
            {
                Gate.Release();
            }
        });

        return Content("started");
    }

    [HttpGet("notify/unsubscribe")]
    public async Task<IActionResult> Unsubscribe(string? t)
    {
        string? userId = null;
        try { userId = _protector.Unprotect(t ?? ""); } catch { }

        if (string.IsNullOrEmpty(userId))
            return Page("This link isn't valid.");

        if (!await _db.NudgeOptOuts.AnyAsync(o => o.UserId == userId))
        {
            _db.NudgeOptOuts.Add(new NudgeOptOut { UserId = userId });
            try { await _db.SaveChangesAsync(); } catch (DbUpdateException) { }
        }
        return Page("You won't get reminder emails from SeekJob anymore. Account emails, like email verification, will still be sent.");
    }

    

    private static ContentResult Page(string msg) => new()
    {
        ContentType = "text/html; charset=utf-8",
        Content = "<!doctype html><meta name='viewport' content='width=device-width,initial-scale=1'>" +
                  "<body style='font-family:Arial,sans-serif;max-width:480px;margin:60px auto;padding:0 16px'>" +
                  "<h2>SeekJob</h2><p>" + msg + "</p><p><a href='/'>Back to SeekJob</a></p></body>"
    };
}