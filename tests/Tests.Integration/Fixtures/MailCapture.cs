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

    /// <summary>While true, sending fails as it does when the mail server can't be reached.</summary>
    public bool Down { get; set; }

    public IReadOnlyList<EmailMessage> SentTo(params string?[] addresses) => [.. _sent.Where(m => addresses.Contains(m.To))];

    /// <summary>The next email to this address, for one that goes out after the answer to the request.</summary>
    public async Task<EmailMessage> NextToAsync(string address, int after = 0)
    {
        for (var waited = 0; waited < 10_000; waited += 25)
        {
            if (SentTo(address) is { } sent && sent.Count > after) return sent[after];
            await Task.Delay(25);
        }
        throw new TimeoutException($"No email was sent to {address} within ten seconds.");
    }

    public Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
    {
        if (Down) return Task.FromException(new IOException("The mail server can't be reached."));
        _sent.Enqueue(message);
        return Task.CompletedTask;
    }

    public void AddTo(IWebHostBuilder builder) =>
        builder.ConfigureTestServices(services => services.AddSingleton<IEmailSender>(this));
}
