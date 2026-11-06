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

    // Validation shared by Post and Edit. Returns the normalised WhatsApp number (or null).
    private async Task<string?> ValidateListingAsync(PostListingVm vm)
    {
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

        return whatsapp;
    }

    // Copies the form values onto a listing (used by Post and Edit).
    private static void ApplyTo(Listing listing, PostListingVm vm, string? whatsapp)
    {
        var hasUrl = !string.IsNullOrWhiteSpace(vm.ApplyUrl);
        var hasEmail = !string.IsNullOrWhiteSpace(vm.ApplyEmail);

        listing.Title = vm.Title.Trim();
        listing.Description = vm.Description.Trim();
        listing.Requirements = vm.Requirements?.Trim();
        listing.OpportunityType = vm.OpportunityType;
        listing.JobType = vm.JobType;
        listing.WorkMode = vm.WorkMode;
        listing.ExperienceLevel = vm.ExperienceLevel;
        listing.State = vm.State.Trim();
        listing.City = vm.City?.Trim();
        listing.SalaryMin = vm.SalaryMin;
        listing.SalaryMax = vm.SalaryMax;
        listing.ApplyMethod = hasUrl ? ApplyMethod.ExternalUrl : hasEmail ? ApplyMethod.Email : ApplyMethod.WhatsApp;
        listing.ApplyUrl = hasUrl ? vm.ApplyUrl!.Trim() : null;
        listing.ApplyEmail = hasEmail ? vm.ApplyEmail!.Trim() : null;
        listing.ApplyWhatsApp = whatsapp;
        listing.CategoryId = vm.CategoryId!.Value;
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

        var whatsapp = await ValidateListingAsync(vm);

        if (!ModelState.IsValid)
        {
            await LoadCategoriesAsync(vm);
            return View(vm);
        }

        var place = string.IsNullOrWhiteSpace(vm.City) ? vm.State : vm.City;

        var listing = new Listing
        {
            Slug = await MakeSlugAsync(vm.Title, place!),
            Status = ListingStatus.PendingReview,
            EmployerProfileId = profile.Id
        };
        ApplyTo(listing, vm, whatsapp);

        _db.Listings.Add(listing);
        await _db.SaveChangesAsync();

        TempData["Success"] = "Your listing was submitted and is waiting for review. It will appear on the site once approved.";
        return RedirectToAction(nameof(Dashboard));
    }

    // Only listings still waiting for review can be edited.
    [HttpGet("employer/edit/{id:int}")]
    public async Task<IActionResult> Edit(int id)
    {
        var profile = await GetProfileAsync();
        if (profile == null) return RedirectToAction("Register", "Account");

        var l = await _db.Listings.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == id && x.EmployerProfileId == profile.Id);
        if (l == null) return NotFound();

        if (l.Status != ListingStatus.PendingReview)
        {
            TempData["Error"] = "Only listings that are waiting for review can be edited.";
            return RedirectToAction(nameof(Dashboard));
        }

        var vm = new PostListingVm
        {
            Title = l.Title,
            Description = l.Description,
            Requirements = l.Requirements,
            OpportunityType = l.OpportunityType,
            JobType = l.JobType,
            WorkMode = l.WorkMode,
            ExperienceLevel = l.ExperienceLevel,
            State = l.State,
            City = l.City,
            SalaryMin = l.SalaryMin,
            SalaryMax = l.SalaryMax,
            ApplyUrl = l.ApplyUrl,
            ApplyEmail = l.ApplyEmail,
            ApplyWhatsApp = l.ApplyWhatsApp,
            CategoryId = l.CategoryId
        };
        await LoadCategoriesAsync(vm);
        ViewData["ListingId"] = id;
        return View(vm);
    }

    [HttpPost("employer/edit/{id:int}"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, PostListingVm vm)
    {
        var profile = await GetProfileAsync();
        if (profile == null) return RedirectToAction("Register", "Account");

        var listing = await _db.Listings
            .FirstOrDefaultAsync(x => x.Id == id && x.EmployerProfileId == profile.Id);
        if (listing == null) return NotFound();

        // Re-checked on save in case the listing was approved while the form was open.
        if (listing.Status != ListingStatus.PendingReview)
        {
            TempData["Error"] = "This listing was already reviewed, so it can no longer be edited.";
            return RedirectToAction(nameof(Dashboard));
        }

        var whatsapp = await ValidateListingAsync(vm);

        if (!ModelState.IsValid)
        {
            await LoadCategoriesAsync(vm);
            ViewData["ListingId"] = id;
            return View(vm);
        }

        ApplyTo(listing, vm, whatsapp);   // slug and status stay the same
        await _db.SaveChangesAsync();

        TempData["Success"] = "Listing updated. It's still waiting for review.";
        return RedirectToAction(nameof(Dashboard));
    }

    [HttpPost("employer/delete/{id:int}"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        var profile = await GetProfileAsync();
        if (profile == null) return RedirectToAction("Register", "Account");

        var listing = await _db.Listings
            .FirstOrDefaultAsync(x => x.Id == id && x.EmployerProfileId == profile.Id);

        if (listing == null)
        {
            TempData["Error"] = "That listing no longer exists.";
            return RedirectToAction(nameof(Dashboard));
        }

        if (listing.Status is not (ListingStatus.Published or ListingStatus.PendingReview or ListingStatus.Rejected))
        {
            TempData["Error"] = "This listing can't be deleted.";
            return RedirectToAction(nameof(Dashboard));
        }

        var title = listing.Title;
        try
        {
            _db.Listings.Remove(listing);
            await _db.SaveChangesAsync();
            TempData["Success"] = $"\"{title}\" was deleted.";
        }
        catch (DbUpdateException)
        {
            _db.ChangeTracker.Clear();
            TempData["Error"] = "We couldn't delete that listing. Please try again.";
        }

        return RedirectToAction(nameof(Dashboard));
    }
}