using System.ComponentModel.DataAnnotations;

namespace SeekJob.Models;

public class Listing
{
    public int Id { get; set; }

    [Required, MaxLength(200)] public string Title { get; set; } = "";
    [Required, MaxLength(250)] public string Slug { get; set; } = "";
    [Required] public string Description { get; set; } = "";
    public string? Requirements { get; set; }

    public OpportunityType OpportunityType { get; set; } = OpportunityType.Job;
    public JobType JobType { get; set; }
    public WorkMode WorkMode { get; set; }
    public ExperienceLevel ExperienceLevel { get; set; }

    [MaxLength(60)] public string State { get; set; } = "";
    [MaxLength(100)] public string? City { get; set; }
    public decimal? SalaryMin { get; set; }
    public decimal? SalaryMax { get; set; }

    public ApplyMethod ApplyMethod { get; set; }
    [MaxLength(500)] public string? ApplyUrl { get; set; }
    [MaxLength(200)] public string? ApplyEmail { get; set; }
    [MaxLength(20)] public string? ApplyWhatsApp { get; set; }

    public ListingStatus Status { get; set; } = ListingStatus.PendingReview;
    public string? RejectionReason { get; set; }
    public ListingTier Tier { get; set; } = ListingTier.Free;
    public DateTime? TierExpiresAt { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? PublishedAt { get; set; }
    public DateTime? ExpiresAt { get; set; }
    public int ViewCount { get; set; }
    public int ReportCount { get; set; }

    public int CategoryId { get; set; }
    public Category Category { get; set; } = null!;
    public int EmployerProfileId { get; set; }
    public EmployerProfile EmployerProfile { get; set; } = null!;
}