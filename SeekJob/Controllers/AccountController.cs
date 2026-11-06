using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.WebUtilities;
using SeekJob.Data;
using SeekJob.Models;
using SeekJob.Services;
using SeekJob.ViewModels;

namespace SeekJob.Controllers;

public class AccountController : Controller
{
    private readonly UserManager<IdentityUser> _users;
    private readonly SignInManager<IdentityUser> _signIn;
    private readonly ApplicationDbContext _db;
    private readonly IAppEmailSender _email;

    public AccountController(
        UserManager<IdentityUser> users,
        SignInManager<IdentityUser> signIn,
        ApplicationDbContext db,
        IAppEmailSender email)
    {
        _users = users;
        _signIn = signIn;
        _db = db;
        _email = email;
    }

    private async Task<bool> SendConfirmationEmailAsync(IdentityUser user)
    {
        var token = await _users.GenerateEmailConfirmationTokenAsync(user);
        var encoded = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));

        var link = Url.Action(nameof(ConfirmEmail), "Account",
            new { userId = user.Id, token = encoded }, Request.Scheme)!;

        var html = $@"
<div style='font-family:Arial,sans-serif;max-width:480px;margin:auto;padding:24px'>
  <h2 style='margin-top:0'>Confirm your email</h2>
  <p>Welcome to SeekJob. Click the button below to verify your email address and activate your employer account.</p>
  <p style='margin:24px 0'>
    <a href='{link}' style='background:#0d6efd;color:#ffffff;padding:12px 24px;text-decoration:none;border-radius:6px;display:inline-block'>Verify email</a>
  </p>
  <p style='color:#777;font-size:12px'>If the button doesn't work, copy this link into your browser:<br>{link}</p>
  <p style='color:#777;font-size:12px'>If you didn't create this account, you can ignore this email.</p>
</div>";

        return await _email.SendAsync(user.Email!, "Verify your SeekJob account", html);
    }

    [HttpGet("account/register")]
    public IActionResult Register() => View(new RegisterVm());

    [HttpPost("account/register"), ValidateAntiForgeryToken]
    [EnableRateLimiting("email")]
    public async Task<IActionResult> Register(RegisterVm vm)
    {
        if (!ModelState.IsValid) return View(vm);

        var user = new IdentityUser { UserName = vm.Email, Email = vm.Email };
        var result = await _users.CreateAsync(user, vm.Password);
        if (!result.Succeeded)
        {
            foreach (var e in result.Errors) ModelState.AddModelError("", e.Description);
            return View(vm);
        }

        await _users.AddToRoleAsync(user, "Employer");

        _db.EmployerProfiles.Add(new EmployerProfile
        {
            UserId = user.Id,
            CompanyName = vm.CompanyName.Trim()
        });
        await _db.SaveChangesAsync();

        // No sign-in until the email is verified.
        await SendConfirmationEmailAsync(user);
        return RedirectToAction(nameof(CheckEmail), new { email = user.Email });
    }

    [HttpGet("account/check-email")]
    public IActionResult CheckEmail(string email) => View(model: email);

    [HttpGet("account/confirm-email")]
    public async Task<IActionResult> ConfirmEmail(string? userId, string? token)
    {
        if (string.IsNullOrEmpty(userId) || string.IsNullOrEmpty(token))
            return RedirectToAction("Index", "Home");

        var user = await _users.FindByIdAsync(userId);
        if (user == null) return View("ConfirmEmail", false);

        string decoded;
        try { decoded = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(token)); }
        catch (FormatException) { return View("ConfirmEmail", false); }

        var result = await _users.ConfirmEmailAsync(user, decoded);
        return View("ConfirmEmail", result.Succeeded);
    }

    [HttpPost("account/resend-confirmation"), ValidateAntiForgeryToken]
    [EnableRateLimiting("email")]
    public async Task<IActionResult> ResendConfirmation(string email)
    {
        if (!string.IsNullOrWhiteSpace(email))
        {
            var user = await _users.FindByEmailAsync(email);
            if (user != null && !user.EmailConfirmed)
                await SendConfirmationEmailAsync(user);
        }

        // Same response whether or not the account exists.
        TempData["Info"] = "If that account exists and isn't verified yet, a new link has been sent.";
        return RedirectToAction(nameof(CheckEmail), new { email });
    }

    [HttpGet("account/login")]
    public IActionResult Login(string? returnUrl = null)
    {
        ViewData["ReturnUrl"] = returnUrl;
        return View(new LoginVm());
    }

    [HttpPost("account/login"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(LoginVm vm, string? returnUrl = null)
    {
        ViewData["ReturnUrl"] = returnUrl;
        if (!ModelState.IsValid) return View(vm);

        var existing = await _users.FindByEmailAsync(vm.Email);
        if (existing != null
            && !existing.EmailConfirmed
            && await _users.CheckPasswordAsync(existing, vm.Password)
            && await _users.IsInRoleAsync(existing, "Employer")
            && !await _users.IsInRoleAsync(existing, "Admin"))
        {
            ModelState.AddModelError("", "Please verify your email before logging in. Check your inbox for the link.");
            ViewData["UnconfirmedEmail"] = existing.Email;
            return View(vm);
        }

        var result = await _signIn.PasswordSignInAsync(vm.Email, vm.Password, vm.RememberMe, lockoutOnFailure: false);
        if (result.Succeeded)
        {
            if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl))
                return LocalRedirect(returnUrl);

            var user = await _users.FindByEmailAsync(vm.Email);
            if (user != null && await _users.IsInRoleAsync(user, "Admin"))
                return Redirect("/admin");
            if (user != null && await _users.IsInRoleAsync(user, "Employer"))
                return RedirectToAction("Dashboard", "Employer");

            return Redirect("/");
        }

        ModelState.AddModelError("", "Invalid email or password.");
        return View(vm);
    }

    [HttpPost("account/logout"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        await _signIn.SignOutAsync();
        return Redirect("/");
    }
}