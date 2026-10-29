using SeekJob.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace SeekJob.Data;

public static class DbSeeder
{
    public static async Task SeedAsync(IServiceProvider sp)
    {
        var db = sp.GetRequiredService<ApplicationDbContext>();
        var roles = sp.GetRequiredService<RoleManager<IdentityRole>>();
        var users = sp.GetRequiredService<UserManager<IdentityUser>>();
        var config = sp.GetRequiredService<IConfiguration>();

        foreach (var r in new[] { "Admin", "Employer", "JobSeeker" })
            if (!await roles.RoleExistsAsync(r))
                await roles.CreateAsync(new IdentityRole(r));

        // Admin account from appsettings
        var adminEmail = config["Admin:Email"];
        var adminPassword = config["Admin:Password"];
        if (!string.IsNullOrWhiteSpace(adminEmail) && !string.IsNullOrWhiteSpace(adminPassword))
        {
            var admin = await users.FindByEmailAsync(adminEmail);
            if (admin == null)
            {
                admin = new IdentityUser { UserName = adminEmail, Email = adminEmail, EmailConfirmed = true };
                var created = await users.CreateAsync(admin, adminPassword);
                if (!created.Succeeded)
                    throw new InvalidOperationException("Could not create admin: " +
                        string.Join("; ", created.Errors.Select(e => e.Description)));
            }
            if (!await users.IsInRoleAsync(admin, "Admin"))
                await users.AddToRoleAsync(admin, "Admin");
        }

        if (!await db.Categories.AnyAsync())
        {
            string[] names = { "Customer Service", "Software & IT", "Sales & Marketing", "Admin & Office",
                               "Banking & Finance", "Education", "Healthcare", "Logistics & Drivers",
                               "Engineering", "Hospitality", "Graduate Trainee", "WAEC/SSCE Entry" };

            db.Categories.AddRange(names.Select(n => new Category
            {
                Name = n,
                Slug = n.ToLower()
                        .Replace("&", "and")
                        .Replace("/", "-")
                        .Replace(" ", "-")
                        .Replace("--", "-")
            }));
            await db.SaveChangesAsync();
        }

        if (config.GetValue<bool>("Seed:SampleListings") && !await db.Listings.AnyAsync())
        {
            var emp = new EmployerProfile { UserId = "seed", CompanyName = "Demo Company Ltd", IsVerified = true };
            db.EmployerProfiles.Add(emp);
            await db.SaveChangesAsync();

            var cat = await db.Categories.FirstAsync();
            for (int i = 1; i <= 25; i++)
            {
                db.Listings.Add(new Listing
                {
                    Title = $"Sample Role {i}",
                    Slug = $"sample-role-{i}",
                    Description = "This is a sample description. Replace with real content.",
                    Requirements = "OND/HND/BSc. 1 year experience.",
                    State = i % 2 == 0 ? "Lagos" : "Abuja",
                    City = i % 2 == 0 ? "Ikeja" : "Wuse",
                    SalaryMin = 150000,
                    SalaryMax = 300000,
                    ApplyMethod = ApplyMethod.Email,
                    ApplyEmail = "jobs@example.com",
                    Status = ListingStatus.Published,
                    PublishedAt = DateTime.UtcNow.AddHours(-i),
                    ExpiresAt = DateTime.UtcNow.AddDays(30),
                    CategoryId = cat.Id,
                    EmployerProfileId = emp.Id
                });
            }
            await db.SaveChangesAsync();
        }
    }
}