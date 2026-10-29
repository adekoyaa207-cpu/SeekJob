using System.ComponentModel.DataAnnotations;

namespace SeekJob.Models;

public class EmployerProfile
{
    public int Id { get; set; }
    public string UserId { get; set; } = "";
    [Required, MaxLength(150)] public string CompanyName { get; set; } = "";
    [MaxLength(300)] public string? Website { get; set; }
    public string? LogoPath { get; set; }
    public string? About { get; set; }
    public bool IsVerified { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public ICollection<Listing> Listings { get; set; } = new List<Listing>();
}