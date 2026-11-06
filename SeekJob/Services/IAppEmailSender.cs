namespace SeekJob.Services;

public interface IAppEmailSender
{
    Task<bool> SendAsync(string to, string subject, string htmlBody);
}