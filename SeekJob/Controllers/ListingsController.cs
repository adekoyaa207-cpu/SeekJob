using SeekJob.Data;
using SeekJob.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.RateLimiting;

namespace SeekJob.Controllers;

public class ListingsController : Controller
{
    private readonly ApplicationDbContext _db;
    public ListingsController(ApplicationDbContext db) => _db = db;

    public class IndexVm
    {
        public List<Listing> Items { get; set; } = new();
        public List<Category> Categories { get; set; } = new();
        public string? Q { get; set; }
        public string? State { get; set; }
        public int? CategoryId { get; set; }
        public int Page { get; set; }
        public int TotalPages { get; set; }
        public int Total { get; set; }
    }

    
    [HttpGet("jobs")]
    public async Task<IActionResult> Index(string? q, string? state, int? categoryId, int page = 1)
    {
        const int pageSize = 20;
        var now = DateTime.UtcNow;

        var query = _db.Listings.AsNoTracking()
            .Include(l => l.EmployerProfile)
            .Include(l => l.Category)
            .Where(l => l.Status == ListingStatus.Published && (l.ExpiresAt == null || l.ExpiresAt > now));

        if (!string.IsNullOrWhiteSpace(q))
            query = query.Where(l => l.Title.Contains(q) || l.Description.Contains(q));
        if (!string.IsNullOrWhiteSpace(state))
            query = query.Where(l => l.State == state);
        if (categoryId.HasValue)
            query = query.Where(l => l.CategoryId == categoryId);

        var total = await query.CountAsync();
        page = Math.Max(1, page);

        var items = await query
            .OrderByDescending(l => l.Tier != ListingTier.Free && l.TierExpiresAt != null && l.TierExpiresAt > now)
            .ThenByDescending(l => l.PublishedAt)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .ToListAsync();

        return View(new IndexVm
        {
            Items = items,
            Categories = await _db.Categories.AsNoTracking().OrderBy(c => c.Name).ToListAsync(),
            Q = q,
            State = state,
            CategoryId = categoryId,
            Page = page,
            Total = total,
            TotalPages = (int)Math.Ceiling(total / (double)pageSize)
        });
    }

    [HttpGet("job/{slug}")]
    public async Task<IActionResult> Details(string slug)
    {
        var listing = await _db.Listings
            .Include(l => l.EmployerProfile)
            .Include(l => l.Category)
            .FirstOrDefaultAsync(l => l.Slug == slug && l.Status == ListingStatus.Published);

        if (listing == null) return NotFound();

        listing.ViewCount++;
        await _db.SaveChangesAsync();
        return View(listing);
    }
    private static readonly string[] ReportReasons =
{
        "Scam or asks for money",
        "Job is expired or already filled",
        "Misleading or false details",
        "Wrong or fake contact details",
        "Other"
    };

    [HttpGet("job/{slug}/report")]
    public async Task<IActionResult> Report(string slug)
    {
        var listing = await _db.Listings.AsNoTracking()
            .Include(l => l.EmployerProfile)
            .FirstOrDefaultAsync(l => l.Slug == slug && l.Status == ListingStatus.Published);

        if (listing == null) return NotFound();

        ViewBag.Reasons = ReportReasons;
        return View(listing);
    }

    [HttpPost("job/{slug}/report"), ValidateAntiForgeryToken]
    [EnableRateLimiting("report")]
    public async Task<IActionResult> SubmitReport(string slug, string reason, string? details)
    {
        var listing = await _db.Listings
            .FirstOrDefaultAsync(l => l.Slug == slug && l.Status == ListingStatus.Published);

        if (listing == null) return NotFound();

        var cookieName = "rep_" + listing.Id;
        if (Request.Cookies.ContainsKey(cookieName))
        {
            TempData["Reported"] = "You have already reported this listing. Our team will review it.";
            return Redirect("/job/" + slug);
        }

        if (!ReportReasons.Contains(reason))
        {
            TempData["ReportError"] = "Please choose a reason.";
            return RedirectToAction(nameof(Report), new { slug });
        }

        var cleanDetails = string.IsNullOrWhiteSpace(details) ? null : details.Trim();
        if (cleanDetails != null && cleanDetails.Length > 1000) cleanDetails = cleanDetails[..1000];

        _db.ListingReports.Add(new ListingReport
        {
            ListingId = listing.Id,
            Reason = reason,
            Details = cleanDetails
        });
        listing.ReportCount++;
        await _db.SaveChangesAsync();
        Response.Cookies.Append(cookieName, "1", new CookieOptions
        {
            Expires = DateTimeOffset.UtcNow.AddDays(30),
            HttpOnly = true,
            SameSite = SameSiteMode.Lax,
            Secure = Request.IsHttps
        });

        TempData["Reported"] = "Thank you. Your report was sent to our team and we will review this listing.";
        return Redirect("/job/" + slug);
    }
}