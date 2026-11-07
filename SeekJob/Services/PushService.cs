using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Options;
using WebPush;

namespace SeekJob.Services;

public class PushOptions
{
    public string PublicKey { get; set; } = "";
    public string PrivateKey { get; set; } = "";
    public string Subject { get; set; } = "https://seekjob.site";
    public string CronKey { get; set; } = "";
    public string BaseUrl { get; set; } = "https://seekjob.site";
}

public enum PushResult { Sent, Gone, Failed }

public class PushService
{
    private readonly PushOptions _o;
    private readonly WebPushClient _client = new();
    private readonly ILogger<PushService> _log;

    public PushService(IOptions<PushOptions> o, ILogger<PushService> log)
    {
        _o = o.Value;
        _log = log;
    }

    public bool Configured => !string.IsNullOrWhiteSpace(_o.PublicKey) && !string.IsNullOrWhiteSpace(_o.PrivateKey);
    public string PublicKey => _o.PublicKey;

    public async Task<PushResult> SendAsync(string endpoint, string p256dh, string auth,
        string title, string body, string url, string tag)
    {
        if (!Configured) return PushResult.Failed;

        var payload = JsonSerializer.Serialize(new { title, body, url, tag });
        try
        {
            await _client.SendNotificationAsync(
                new PushSubscription(endpoint, p256dh, auth),
                payload,
                new VapidDetails(_o.Subject, _o.PublicKey, _o.PrivateKey));
            return PushResult.Sent;
        }
        catch (WebPushException ex) when (ex.StatusCode is HttpStatusCode.Gone or HttpStatusCode.NotFound)
        {
            return PushResult.Gone;   // user uninstalled or revoked permission
        }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "Push send failed");
            return PushResult.Failed;
        }
    }
}