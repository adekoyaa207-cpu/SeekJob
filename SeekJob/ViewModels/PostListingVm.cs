using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.Rendering;
using SeekJob.Models;

namespace SeekJob.ViewModels;

public class PostListingVm
{
    [Required, MaxLength(200)]
    public string Title { get; set; } = "";

    [Required]
    public string Description { get; set; } = "";

    public string? Requirements { get; set; }

    [Required(ErrorMessage = "Please select a category.")]
    public int? CategoryId { get; set; }

    [Display(Name = "Opportunity type")]
    public OpportunityType OpportunityType { get; set; } = OpportunityType.Job;

    [Display(Name = "Job type")]
    public JobType JobType { get; set; }

    [Display(Name = "Work mode")]
    public WorkMode WorkMode { get; set; }

    [Display(Name = "Experience level")]
    public ExperienceLevel ExperienceLevel { get; set; }

    [Required, MaxLength(60)]
    public string State { get; set; } = "";

    [MaxLength(100)]
    public string? City { get; set; }

    [Range(0, 100000000), Display(Name = "Minimum salary (₦)")]
    public decimal? SalaryMin { get; set; }

    [Range(0, 100000000), Display(Name = "Maximum salary (₦)")]
    public decimal? SalaryMax { get; set; }

    [MaxLength(500), Display(Name = "Application link")]
    public string? ApplyUrl { get; set; }

    [MaxLength(200), EmailAddress, Display(Name = "Application email")]
    public string? ApplyEmail { get; set; }

    [MaxLength(25), Display(Name = "WhatsApp number")]
    public string? ApplyWhatsApp { get; set; }

    public List<SelectListItem> Categories { get; set; } = new();
}