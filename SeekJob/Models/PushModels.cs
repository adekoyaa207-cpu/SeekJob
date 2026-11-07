using System.ComponentModel.DataAnnotations;

namespace SeekJob.Models;

public enum InterestKind { Saved = 1, Viewed = 2 }

public class PushDevice
{
    public int Id { get; set; }
    [Required, MaxLength(1000)] public string Endpoint { get; set; } = "";
    [Required, MaxLength(200)] public string P256dh { get; set; } = "";
    [Required, MaxLength(100)] public string Auth { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? LastPushAt { get; set; }
    public DateTime? LastDigestAt { get; set; }
    public List<PushInterest> Interests { get; set; } = new();
}

public class PushInterest
{
    public int Id { get; set; }
    public int PushDeviceId { get; set; }
    public PushDevice PushDevice { get; set; } = null!;
    public int ListingId { get; set; }          // no FK on purpose: employers can delete listings
    public int EmployerProfileId { get; set; }
    public InterestKind Kind { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? RemindedAt { get; set; }
}

public static class NudgeKinds
{
    public const string Inactive = "Inactive";
    public const string Views100 = "Views100";
}

public class EmployerNudge
{
    public int Id { get; set; }
    public int EmployerProfileId { get; set; }
    [MaxLength(30)] public string Kind { get; set; } = "";
    public int? ListingId { get; set; }
    public DateTime SentAt { get; set; } = DateTime.UtcNow;
}

public class NudgeOptOut
{
    public int Id { get; set; }
    [Required, MaxLength(450)] public string UserId { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}