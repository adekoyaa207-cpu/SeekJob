namespace SeekJob.ViewModels;

public class PickerOption
{
    public string Value { get; set; } = "";
    public string Text { get; set; } = "";
    public PickerOption(string value, string text) { Value = value; Text = text; }
}

public class PickerVm
{
    public string Name { get; set; } = "";          // form field name, e.g. "state"
    public string Title { get; set; } = "";         // heading inside the sheet
    public string AllLabel { get; set; } = "All";   // text for the "no filter" choice
    public string? Selected { get; set; }
    public bool Searchable { get; set; }
    public bool Large { get; set; }                 // bigger field for the home page hero
    public List<PickerOption> Options { get; set; } = new();
}