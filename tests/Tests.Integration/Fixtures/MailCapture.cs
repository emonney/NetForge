using System.Collections.Concurrent;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using NetForge.Server.Platform.Email;

namespace NetForge.Tests.Integration.Fixtures;

/// <summary>Collects the emails the app sends, in place of the sender that logs them. Where jobs
/// send emails, another test's may go out from this host, so ask for the address in question.</summary>
public sealed class MailCapture : IEmailSender
{
    private readonly ConcurrentQueue<EmailMessage> _sent = new();

    public IReadOnlyList<EmailMessage> SentTo(params string?[] addresses) => [.. _sent.Where(m => addresses.Contains(m.To))];

    public Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
    {
        _sent.Enqueue(message);
        return Task.CompletedTask;
    }

    public void AddTo(IWebHostBuilder builder) =>
        builder.ConfigureTestServices(services => services.AddSingleton<IEmailSender>(this));
}
