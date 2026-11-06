using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SeekJob.Data;
using SeekJob.Models;

namespace SeekJob.Controllers;

public class SavedController : Controller
{
    private readonly ApplicationDbContext _db;

    public SavedController(ApplicationDbContext db) => _db = db;

    [HttpGet("saved")]
    public IActionResult Index() => View();

    [HttpGet("saved/cards")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> Cards(string? ids)
    {
        var wanted = (ids ?? "")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(s => int.TryParse(s, out var n) ? n : 0)
            .Where(n => n > 0)
            .Distinct()
            .Take(100)
            .ToList();

        if (wanted.Count == 0)
            return PartialView("_SavedCards", new List<Listing>());

        var now = DateTime.UtcNow;
        var items = await _db.Listings.AsNoTracking()
            .Include(l => l.EmployerProfile)
            .Where(l => wanted.Contains(l.Id)
                        && l.Status == ListingStatus.Published
                        && (l.ExpiresAt == null || l.ExpiresAt > now))
            .OrderByDescending(l => l.PublishedAt)
            .ToListAsync();

        return PartialView("_SavedCards", items);
    }
}