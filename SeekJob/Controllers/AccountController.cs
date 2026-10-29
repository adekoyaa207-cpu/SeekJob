using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using SeekJob.Data;
using SeekJob.Models;
using SeekJob.ViewModels;

namespace SeekJob.Controllers;

public class AccountController : Controller
{
    private readonly UserManager<IdentityUser> _users;
    private readonly SignInManager<IdentityUser> _signIn;
    private readonly ApplicationDbContext _db;

    public AccountController(UserManager<IdentityUser> users, SignInManager<IdentityUser> signIn, ApplicationDbContext db)
    {
        _users = users;
        _signIn = signIn;
        _db = db;
    }

    [HttpGet("account/register")]
    public IActionResult Register() => View(new RegisterVm());

    [HttpPost("account/register"), ValidateAntiForgeryToken]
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

        await _signIn.SignInAsync(user, isPersistent: false);
        return RedirectToAction("Post", "Employer");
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