using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using SeekJob.Data;
using SeekJob.Models;
using SeekJob.ViewModels;

namespace SeekJob.Controllers;

[Authorize(Roles = "Employer")]
public class EmployerController : Controller
{
    private readonly ApplicationDbContext _db;
    private readonly UserManager<IdentityUser> _users;

    public EmployerController(ApplicationDbContext db, UserManager<IdentityUser> users)
    {
        _db = db;
        _users = users;
    }

    private async Task<EmployerProfile?> GetProfileAsync()
    {
        var userId = _users.GetUserId(User);
        return await _db.EmployerProfiles.FirstOrDefaultAsync(e => e.UserId == userId);
    }

    private async Task LoadCategoriesAsync(PostListingVm vm)
    {
        vm.Categories = await _db.Categories.AsNoTracking()
            .OrderBy(c => c.Name)
            .Select(c => new SelectListItem { Value = c.Id.ToString(), Text = c.Name })
            .ToListAsync();
    }

    private async Task<string> MakeSlugAsync(string title, string place)
    {
        var baseSlug = Regex.Replace((title + " " + place).ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-');
        if (baseSlug.Length > 200) baseSlug = baseSlug[..200].TrimEnd('-');
        if (baseSlug.Length == 0) baseSlug = "listing";

        var slug = baseSlug;
        var n = 2;
        while (await _db.Listings.AnyAsync(l => l.Slug == slug))
            slug = $"{baseSlug}-{n++}";
        return slug;
    }

    // Accepts 08012345678, +234 801 234 5678, 2348012345678, 002348012345678.
    // Returns digits only in international format, or null if invalid.
    private static string? NormalizeWhatsApp(string input)
    {
        var digits = new string(input.Where(char.IsDigit).ToArray());

        if (digits.StartsWith("00"))
        {
            digits = digits[2..];
        }
        else if (digits.StartsWith("0"))
        {
            if (digits.Length != 11) return null;
            digits = "234" + digits[1..];
        }

        if (digits.StartsWith("234") && digits.Length != 13) return null;
        return digits.Length is >= 10 and <= 15 ? digits : null;
    }

    [HttpGet("employer/dashboard")]
    public async Task<IActionResult> Dashboard()
    {
        var profile = await GetProfileAsync();
        if (profile == null) return RedirectToAction("Register", "Account");

        var items = await _db.Listings.AsNoTracking()
            .Where(l => l.EmployerProfileId == profile.Id)
            .OrderByDescending(l => l.CreatedAt)
            .ToListAsync();

        return View(items);
    }

    [HttpGet("employer/post")]
    public async Task<IActionResult> Post()
    {
        var vm = new PostListingVm();
        await LoadCategoriesAsync(vm);
        return View(vm);
    }

    [HttpPost("employer/post"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Post(PostListingVm vm)
    {
        var profile = await GetProfileAsync();
        if (profile == null) return RedirectToAction("Register", "Account");

        var hasUrl = !string.IsNullOrWhiteSpace(vm.ApplyUrl);
        var hasEmail = !string.IsNullOrWhiteSpace(vm.ApplyEmail);
        var hasWhatsApp = !string.IsNullOrWhiteSpace(vm.ApplyWhatsApp);

        if (!hasUrl && !hasEmail && !hasWhatsApp)
            ModelState.AddModelError("", "Add at least one way for people to apply: a link, an email address, or a WhatsApp number.");

        if (hasUrl)
        {
            if (!Uri.TryCreate(vm.ApplyUrl!.Trim(), UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
                ModelState.AddModelError(nameof(vm.ApplyUrl), "Link must start with http:// or https://");
        }

        string? whatsapp = null;
        if (hasWhatsApp)
        {
            whatsapp = NormalizeWhatsApp(vm.ApplyWhatsApp!);
            if (whatsapp == null)
                ModelState.AddModelError(nameof(vm.ApplyWhatsApp), "Enter a valid WhatsApp number, e.g. 08012345678 or +2348012345678.");
        }

        if (vm.SalaryMin.HasValue && vm.SalaryMax.HasValue && vm.SalaryMax < vm.SalaryMin)
            ModelState.AddModelError(nameof(vm.SalaryMax), "Maximum salary cannot be lower than minimum salary.");

        if (vm.CategoryId.HasValue && !await _db.Categories.AnyAsync(c => c.Id == vm.CategoryId))
            ModelState.AddModelError(nameof(vm.CategoryId), "Invalid category.");

        if (!ModelState.IsValid)
        {
            await LoadCategoriesAsync(vm);
            return View(vm);
        }

        var place = string.IsNullOrWhiteSpace(vm.City) ? vm.State : vm.City;

        var listing = new Listing
        {
            Title = vm.Title.Trim(),
            Slug = await MakeSlugAsync(vm.Title, place!),
            Description = vm.Description.Trim(),
            Requirements = vm.Requirements?.Trim(),
            OpportunityType = vm.OpportunityType,
            JobType = vm.JobType,
            WorkMode = vm.WorkMode,
            ExperienceLevel = vm.ExperienceLevel,
            State = vm.State.Trim(),
            City = vm.City?.Trim(),
            SalaryMin = vm.SalaryMin,
            SalaryMax = vm.SalaryMax,
            ApplyMethod = hasUrl ? ApplyMethod.ExternalUrl : hasEmail ? ApplyMethod.Email : ApplyMethod.WhatsApp,
            ApplyUrl = hasUrl ? vm.ApplyUrl!.Trim() : null,
            ApplyEmail = hasEmail ? vm.ApplyEmail!.Trim() : null,
            ApplyWhatsApp = whatsapp,
            Status = ListingStatus.PendingReview,
            CategoryId = vm.CategoryId!.Value,
            EmployerProfileId = profile.Id
        };

        _db.Listings.Add(listing);
        await _db.SaveChangesAsync();

        TempData["Success"] = "Your listing was submitted and is waiting for review. It will appear on the site once approved.";
        return RedirectToAction(nameof(Dashboard));
    }
}