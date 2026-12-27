namespace NetForge.Server.Platform.Email;

public sealed record EmailMessage(
    string To,
    string Subject,
    string HtmlBody,
    string? TextBody = null,
    string? From = null);

/// <summary>
/// Sends one email. Without a mail server in the configuration it's written to the log with a loud NOT-SENT warning
/// (<see cref="DevConsoleEmailSender"/>), with one it goes out over SMTP (<see cref="SmtpEmailSender"/>).
/// </summary>
public interface IEmailSender
{
    Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default);
}
