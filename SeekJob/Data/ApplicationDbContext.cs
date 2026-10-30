using SeekJob.Models;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace SeekJob.Data;

public class ApplicationDbContext : IdentityDbContext<IdentityUser>, IDataProtectionKeyContext
{
    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : base(options) { }

    public DbSet<Listing> Listings => Set<Listing>();
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<EmployerProfile> EmployerProfiles => Set<EmployerProfile>();
    public DbSet<SavedListing> SavedListings => Set<SavedListing>();
    public DbSet<ListingReport> ListingReports => Set<ListingReport>();
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);
        b.Entity<Listing>().HasIndex(x => x.Slug).IsUnique();
        b.Entity<Listing>().HasIndex(x => new { x.Status, x.PublishedAt });
        b.Entity<Listing>().Property(x => x.SalaryMin).HasPrecision(18, 2);
        b.Entity<Listing>().Property(x => x.SalaryMax).HasPrecision(18, 2);
        b.Entity<Category>().HasIndex(x => x.Slug).IsUnique();
    }
}