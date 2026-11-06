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
        public JobType? JobType { get; set; }
        public WorkMode? WorkMode { get; set; }
        public ExperienceLevel? Experience { get; set; }
        public decimal? MinSalary { get; set; }
        public string Sort { get; set; } = "recommended";
        public int Page { get; set; }
        public int TotalPages { get; set; }
        public int Total { get; set; }
    }

    private int GetSeed()
    {
        if (Request.Cookies.TryGetValue("sj_seed", out var v) && int.TryParse(v, out var s) && s > 0)
            return s;

        s = Random.Shared.Next(1000, 9999);
        Response.Cookies.Append("sj_seed", s.ToString(), new CookieOptions
        {
            HttpOnly = true,
            IsEssential = true,
            SameSite = SameSiteMode.Lax,
            Secure = Request.IsHttps
        });
        return s;
    }

    [HttpGet("jobs")]
    public async Task<IActionResult> Index(
        string? q, string? state, int? categoryId,
        JobType? jobType, WorkMode? workMode, ExperienceLevel? experience,
        decimal? minSalary, string? sort, int page = 1)
    {
        const int pageSize = 20;
        var now = DateTime.UtcNow;
        var seed = GetSeed();

        q = string.IsNullOrWhiteSpace(q) ? null : q.Trim();
        if (minSalary.HasValue && minSalary.Value <= 0) minSalary = null;
        sort = sort is "newest" or "salary" ? sort : "recommended";

        var query = _db.Listings.AsNoTracking()
            .Include(l => l.EmployerProfile)
            .Include(l => l.Category)
            .Where(l => l.Status == ListingStatus.Published && (l.ExpiresAt == null || l.ExpiresAt > now));

        if (q != null)
        {
            // ILike = case-insensitive on PostgreSQL ("driver" now matches "Driver").
            var pattern = "%" + q.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
            query = query.Where(l => EF.Functions.ILike(l.Title, pattern) || EF.Functions.ILike(l.Description, pattern));
        }
        if (!string.IsNullOrWhiteSpace(state))
            query = query.Where(l => l.State == state);
        if (categoryId.HasValue)
            query = query.Where(l => l.CategoryId == categoryId);
        if (jobType.HasValue)
            query = query.Where(l => l.JobType == jobType.Value);
        if (workMode.HasValue)
            query = query.Where(l => l.WorkMode == workMode.Value);
        if (experience.HasValue)
            query = query.Where(l => l.ExperienceLevel == experience.Value);
        if (minSalary.HasValue)
            query = query.Where(l => (l.SalaryMax ?? l.SalaryMin) >= minSalary.Value);

        var total = await query.CountAsync();
        var totalPages = (int)Math.Ceiling(total / (double)pageSize);
        page = Math.Clamp(page, 1, Math.Max(1, totalPages));

        IOrderedQueryable<Listing> ordered = sort switch
        {
            "newest" => query
                .OrderByDescending(l => l.Tier != ListingTier.Free && l.TierExpiresAt != null && l.TierExpiresAt > now)
                .ThenByDescending(l => l.PublishedAt),

            // Listings with no salary go last (PostgreSQL would otherwise put NULLs first on DESC).
            "salary" => query
                .OrderByDescending(l => (l.SalaryMax ?? l.SalaryMin) != null)
                .ThenByDescending(l => l.SalaryMax ?? l.SalaryMin)
                .ThenByDescending(l => l.PublishedAt),

            _ => query
                .OrderByDescending(l => l.Tier != ListingTier.Free && l.TierExpiresAt != null && l.TierExpiresAt > now)
                .ThenBy(l => (l.Id * seed) % 10007)
                .ThenByDescending(l => l.PublishedAt)
        };

        var items = await ordered
            .Skip((page - 1) * pageSize).Take(pageSize)
            .ToListAsync();

        return View(new IndexVm
        {
            Items = items,
            Categories = await _db.Categories.AsNoTracking().OrderBy(c => c.Name).ToListAsync(),
            Q = q,
            State = state,
            CategoryId = categoryId,
            JobType = jobType,
            WorkMode = workMode,
            Experience = experience,
            MinSalary = minSalary,
            Sort = sort,
            Page = page,
            Total = total,
            TotalPages = totalPages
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

        TempData["Reported"] = "Thank you. Your report was sent to our team and we will review this listing.";
        return Redirect("/job/" + slug);
    }
}