namespace SeekJob.Models;

public class Category
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Slug { get; set; } = "";
    public ICollection<Listing> Listings { get; set; } = new List<Listing>();
}