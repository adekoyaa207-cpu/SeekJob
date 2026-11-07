using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SeekJob.Services;
using SeekJob.Data;
using SeekJob.Models;
namespace SeekJob.Controllers;

[Authorize(Roles = "Admin")]
[Route("admin")]
public class AdminController : Controller
{
    private readonly ApplicationDbContext _db;
    private readonly IServiceScopeFactory _scopes;

    public AdminController(ApplicationDbContext db, IServiceScopeFactory scopes)
    {
        _db = db;
        _scopes = scopes;
    }

    public class RecentEmployer
    {
        public string Company { get; set; } = "";
        public string Email { get; set; } = "";
        public DateTime JoinedAt { get; set; }
    }

    public class AdminIndexVm
    {
        public ListingStatus Status { get; set; }
        public bool ShowReported { get; set; }
        public List<Listing> Items { get; set; } = new();
        public int Pending { get; set; }
        public int Published { get; set; }
        public int Rejected { get; set; }
        public int Reported { get; set; }

        public int Employers { get; set; }
        public int NewEmployers7d { get; set; }
        public long TotalViews { get; set; }
        public List<RecentEmployer> RecentEmployers { get; set; } = new();
    }

    [HttpGet("")]
    public async Task<IActionResult> Index(ListingStatus status = ListingStatus.PendingReview, string? view = null)
    {
        var showReported = view == "reported";

        var counts = await _db.Listings
            .GroupBy(l => l.Status)
            .Select(g => new { Status = g.Key, N = g.Count() })
            .ToListAsync();

        int Count(ListingStatus s) => counts.FirstOrDefault(c => c.Status == s)?.N ?? 0;

        var reportedCount = await _db.Listings
            .CountAsync(l => l.Status == ListingStatus.Published && l.ReportCount > 0);

        IQueryable<Listing> query = _db.Listings.AsNoTracking()
            .Include(l => l.EmployerProfile)
            .Include(l => l.Category);

        query = showReported
            ? query.Where(l => l.Status == ListingStatus.Published && l.ReportCount > 0)
                   .OrderByDescending(l => l.ReportCount)
            : query.Where(l => l.Status == status)
                   .OrderBy(l => l.CreatedAt);

        var items = await query.Take(200).ToListAsync();

        var weekAgo = DateTime.UtcNow.AddDays(-7);
        var employers = await _db.EmployerProfiles.CountAsync(e => e.UserId != "seed");
        var newEmployers = await _db.EmployerProfiles.CountAsync(e => e.UserId != "seed" && e.CreatedAt >= weekAgo);
        var totalViews = await _db.Listings.SumAsync(l => (long)l.ViewCount);

        var recent = await (from e in _db.EmployerProfiles.AsNoTracking()
                            join u in _db.Users.AsNoTracking() on e.UserId equals u.Id
                            orderby e.CreatedAt descending
                            select new RecentEmployer
                            {
                                Company = e.CompanyName,
                                Email = u.Email ?? "",
                                JoinedAt = e.CreatedAt
                            }).Take(5).ToListAsync();

        return View(new AdminIndexVm
        {
            Status = status,
            ShowReported = showReported,
            Items = items,
            Pending = Count(ListingStatus.PendingReview),
            Published = Count(ListingStatus.Published),
            Rejected = Count(ListingStatus.Rejected),
            Reported = reportedCount,
            Employers = employers,
            NewEmployers7d = newEmployers,
            TotalViews = totalViews,
            RecentEmployers = recent
        });
    }

    [HttpGet("review/{id:int}")]
    public async Task<IActionResult> Review(int id)
    {
        var listing = await _db.Listings
            .Include(l => l.EmployerProfile)
            .Include(l => l.Category)
            .FirstOrDefaultAsync(l => l.Id == id);

        if (listing == null) return NotFound();

        ViewBag.Reports = await _db.ListingReports.AsNoTracking()
            .Where(r => r.ListingId == id)
            .OrderByDescending(r => r.CreatedAt)
            .ToListAsync();

        return View(listing);
    }

    [HttpPost("approve/{id:int}"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Approve(int id)
    {
        var listing = await _db.Listings.FirstOrDefaultAsync(l => l.Id == id);
        if (listing == null) return NotFound();

        var wasLive = listing.Status == ListingStatus.Published;

        listing.Status = ListingStatus.Published;
        listing.PublishedAt = DateTime.UtcNow;
        listing.ExpiresAt = DateTime.UtcNow.AddDays(30);
        listing.RejectionReason = null;
        await _db.SaveChangesAsync();

        if (!wasLive)
        {
            var listingId = listing.Id;
            var log = HttpContext.RequestServices.GetRequiredService<ILogger<AdminController>>();
            _ = Task.Run(async () =>
            {
                try
                {
                    using var scope = _scopes.CreateScope();
                    var notify = scope.ServiceProvider.GetRequiredService<NotificationService>();
                    await notify.NotifyNewListingAsync(listingId);
                }
                catch (Exception ex)
                {
                    log.LogError(ex, "New-listing notification failed for {Id}", listingId);
                }
            });
        }

        TempData["Success"] = $"\"{listing.Title}\" is now live.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost("reject/{id:int}"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Reject(int id, string? reason)
    {
        var listing = await _db.Listings.FirstOrDefaultAsync(l => l.Id == id);
        if (listing == null) return NotFound();

        if (string.IsNullOrWhiteSpace(reason))
        {
            TempData["Error"] = "Please give a reason so the employer knows what to fix.";
            return RedirectToAction(nameof(Review), new { id });
        }

        listing.Status = ListingStatus.Rejected;
        listing.RejectionReason = reason.Trim();
        listing.PublishedAt = null;
        await _db.SaveChangesAsync();

        TempData["Success"] = $"\"{listing.Title}\" was taken down.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost("dismiss-reports/{id:int}"), ValidateAntiForgeryToken]
    public async Task<IActionResult> DismissReports(int id)
    {
        var listing = await _db.Listings.FirstOrDefaultAsync(l => l.Id == id);
        if (listing == null) return NotFound();

        var reports = await _db.ListingReports.Where(r => r.ListingId == id).ToListAsync();
        _db.ListingReports.RemoveRange(reports);
        listing.ReportCount = 0;
        await _db.SaveChangesAsync();

        TempData["Success"] = $"Reports on \"{listing.Title}\" were dismissed. The listing stays live.";
        return Redirect("/admin?view=reported");
    }
}