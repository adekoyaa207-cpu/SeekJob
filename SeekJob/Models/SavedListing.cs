namespace SeekJob.Models;

public class SavedListing
{
    public int Id { get; set; }
    public string UserId { get; set; } = "";
    public int ListingId { get; set; }
    public Listing Listing { get; set; } = null!;
    public DateTime SavedAt { get; set; } = DateTime.UtcNow;
}