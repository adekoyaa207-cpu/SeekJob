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
    public DbSet<PushDevice> PushDevices => Set<PushDevice>();
    public DbSet<PushInterest> PushInterests => Set<PushInterest>();
    public DbSet<EmployerNudge> EmployerNudges => Set<EmployerNudge>();
    public DbSet<NudgeOptOut> NudgeOptOuts => Set<NudgeOptOut>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);
        b.Entity<Listing>().HasIndex(x => x.Slug).IsUnique();
        b.Entity<Listing>().HasIndex(x => new { x.Status, x.PublishedAt });
        b.Entity<Listing>().Property(x => x.SalaryMin).HasPrecision(18, 2);
        b.Entity<Listing>().Property(x => x.SalaryMax).HasPrecision(18, 2);
        b.Entity<Category>().HasIndex(x => x.Slug).IsUnique();

        b.Entity<PushDevice>().HasIndex(x => x.Endpoint).IsUnique();
        b.Entity<PushInterest>().HasIndex(x => new { x.PushDeviceId, x.ListingId, x.Kind }).IsUnique();
        b.Entity<PushInterest>().HasIndex(x => x.EmployerProfileId);
        b.Entity<EmployerNudge>().HasIndex(x => new { x.EmployerProfileId, x.Kind, x.ListingId });
        b.Entity<NudgeOptOut>().HasIndex(x => x.UserId).IsUnique();
    }
}