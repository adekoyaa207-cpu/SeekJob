using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.Extensions.Options;

namespace SeekJob.Services;

public class ResendOptions
{
    public string ApiKey { get; set; } = "";
    public string From { get; set; } = "SeekJob <noreply@seekjob.site>";
}

public class ResendEmailSender : IAppEmailSender
{
    private readonly HttpClient _http;
    private readonly ResendOptions _options;
    private readonly ILogger<ResendEmailSender> _logger;

    public ResendEmailSender(HttpClient http, IOptions<ResendOptions> options, ILogger<ResendEmailSender> logger)
    {
        _http = http;
        _options = options.Value;
        _logger = logger;

        _http.BaseAddress = new Uri("https://api.resend.com/");
        _http.Timeout = TimeSpan.FromSeconds(15);
        _http.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", _options.ApiKey);
    }

    public async Task<bool> SendAsync(string to, string subject, string htmlBody)
    {
        if (string.IsNullOrWhiteSpace(_options.ApiKey))
        {
            _logger.LogError("Resend:ApiKey is not configured. Email to {To} was not sent.", to);
            return false;
        }

        try
        {
            var response = await _http.PostAsJsonAsync("emails", new
            {
                from = _options.From,
                to = new[] { to },
                subject,
                html = htmlBody
            });

            if (response.IsSuccessStatusCode) return true;

            var error = await response.Content.ReadAsStringAsync();
            _logger.LogError("Resend rejected email to {To} ({Status}): {Error}", to, (int)response.StatusCode, error);
            return false;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Email send failed for {To}", to);
            return false;
        }
    }
}