using Microsoft.AspNetCore.Html;

namespace SeekJob.Helpers;

public static class TimeExtensions
{
    // mode: "date" (12 Mar 2026), "datetime" (12 Mar 2026, 3:45 PM), "ago" (2 hr ago)
    public static IHtmlContent LocalTime(this DateTime? value, string mode = "date")
        => value.HasValue ? value.Value.LocalTime(mode) : HtmlString.Empty;

    public static IHtmlContent LocalTime(this DateTime value, string mode = "date")
    {
        var utc = value.Kind == DateTimeKind.Unspecified
            ? DateTime.SpecifyKind(value, DateTimeKind.Utc)
            : value.ToUniversalTime();

        var iso = utc.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'");
        var fallback = utc.ToString("dd MMM yyyy") + " UTC"; // only shown if JavaScript is off
        return new HtmlString($"<time class=\"local-time\" datetime=\"{iso}\" data-mode=\"{mode}\">{fallback}</time>");
    }
}