using System.Text;
using System.Xml.Linq;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SeekJob.Data;
using SeekJob.Models;

namespace SeekJob.Controllers;

public class SeoController : Controller
{
    private readonly ApplicationDbContext _db;
    private readonly IConfiguration _config;

    public SeoController(ApplicationDbContext db, IConfiguration config)
    {
        _db = db;
        _config = config;
    }

    [HttpGet("sitemap.xml")]
    public async Task<IActionResult> Sitemap()
    {
        var configured = _config["Site:BaseUrl"]?.TrimEnd('/');
        var baseUrl = string.IsNullOrWhiteSpace(configured)
            ? $"{Request.Scheme}://{Request.Host}"
            : configured;

        var now = DateTime.UtcNow;
        var listings = await _db.Listings.AsNoTracking()
            .Where(l => l.Status == ListingStatus.Published && (l.ExpiresAt == null || l.ExpiresAt > now))
            .OrderByDescending(l => l.PublishedAt)
            .Take(5000)
            .Select(l => new { l.Slug, l.PublishedAt, l.CreatedAt })
            .ToListAsync();

        XNamespace ns = "http://www.sitemaps.org/schemas/sitemap/0.9";
        var urlset = new XElement(ns + "urlset");

        void Add(string path, DateTime? lastmod, string changefreq, string priority)
        {
            var url = new XElement(ns + "url", new XElement(ns + "loc", baseUrl + path));
            if (lastmod.HasValue)
                url.Add(new XElement(ns + "lastmod", lastmod.Value.ToString("yyyy-MM-dd")));
            url.Add(new XElement(ns + "changefreq", changefreq), new XElement(ns + "priority", priority));
            urlset.Add(url);
        }

        Add("/", null, "daily", "1.0");
        Add("/jobs", listings.FirstOrDefault()?.PublishedAt, "hourly", "0.9");
        Add("/about", null, "monthly", "0.3");
        Add("/contact", null, "monthly", "0.3");
        Add("/home/privacy", null, "yearly", "0.2");
        Add("/terms", null, "yearly", "0.2");

        foreach (var l in listings)
            Add("/job/" + l.Slug, l.PublishedAt ?? l.CreatedAt, "weekly", "0.7");

        var doc = new XDocument(new XDeclaration("1.0", "utf-8", null), urlset);
        return Content(doc.Declaration + Environment.NewLine + doc.ToString(), "application/xml", Encoding.UTF8);
    }
}