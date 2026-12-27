using System.Text;
using Microsoft.AspNetCore.WebUtilities;
using NetForge.Server.Data;
using NetForge.Server.Platform.Email;

namespace NetForge.Server.Features.Auth;

/// <summary>
/// Composes and sends the transactional auth emails. Identity tokens contain characters that
/// aren't URL-safe, so they're Base64Url-encoded into the link and decoded on the way back in.
/// Links target the SPA origin (<paramref name="clientBaseUrl"/>), not the API.
/// </summary>
internal static class AuthEmails
{
    /// <summary>
    /// Sends an email that an anonymous request asked for, once its answer is out. Waiting for the mail server would
    /// make the answer slower for an address that has an account, which is as good as saying so. For the same reason
    /// a failure is only logged.
    /// </summary>
    public static void SendAfterResponse(HttpContext http, AppUser user, Func<IEmailSender, Task> send)
    {
        var scopes = http.RequestServices.GetRequiredService<IServiceScopeFactory>();
        var logger = http.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(AuthEmails));
        http.Response.OnCompleted(() =>
        {
            _ = Task.Run(SendAsync); // not awaited, or the connection's next request would show how long it took
            return Task.CompletedTask;
        });

        async Task SendAsync()
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await send(scope.ServiceProvider.GetRequiredService<IEmailSender>());
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "An email to user {UserId} was not sent.", user.Id);
            }
        }
    }

    public static Task SendEmailConfirmationAsync(
        IEmailSender email, AppUser user, string token, string clientBaseUrl, string product, string? brandColor,
        CancellationToken ct)
    {
        var link = $"{clientBaseUrl}/verify-email?userId={Uri.EscapeDataString(user.Id)}&token={Encode(token)}";
        var html = EmailLayout.Render(product, brandColor,
            "Confirm your email",
            $"Welcome to {product}! Confirm your email address to activate your account.",
            "Confirm email", link);
        return email.SendAsync(
            new EmailMessage(user.Email!, $"Confirm your {product} account", html,
                TextBody: $"Confirm your {product} account: {link}"), ct);
    }

    public static Task SendPasswordResetAsync(
        IEmailSender email, AppUser user, string token, string clientBaseUrl, string product, string? brandColor,
        CancellationToken ct)
    {
        var link = $"{clientBaseUrl}/reset-password?email={Uri.EscapeDataString(user.Email!)}&token={Encode(token)}";
        var html = EmailLayout.Render(product, brandColor,
            "Reset your password",
            "We received a request to reset your password. This link expires shortly. If you didn't ask for this, you can ignore this email.",
            "Reset password", link);
        return email.SendAsync(
            new EmailMessage(user.Email!, $"Reset your {product} password", html,
                TextBody: $"Reset your {product} password: {link}"), ct);
    }

    /// <summary>For somebody who signs up with an address that has an account nobody ever confirmed. It may be their own
    /// or somebody else's, and the link settles that: it's a reset link, so an earlier password stops working.</summary>
    public static Task SendFinishSignUpAsync(
        IEmailSender email, AppUser user, string token, string clientBaseUrl, string product, string? brandColor,
        CancellationToken ct)
    {
        var link = $"{clientBaseUrl}/reset-password?email={Uri.EscapeDataString(user.Email!)}&token={Encode(token)}";
        const string text =
            "Somebody, probably you, signed up with this email address more than once. Choose the password for your " +
            "account to finish. If it wasn't you, you can ignore this email.";
        var html = EmailLayout.Render(product, brandColor, "Finish signing up", text, "Choose a password", link);
        return email.SendAsync(
            new EmailMessage(user.Email!, $"Finish signing up for {product}", html, TextBody: $"{text} {link}"), ct);
    }

    /// <summary>For somebody who signs up with an address that already has an account. The screen can't tell them.</summary>
    public static Task SendAlreadyRegisteredAsync(
        IEmailSender email, AppUser user, string clientBaseUrl, string product, string? brandColor, CancellationToken ct)
    {
        var link = $"{clientBaseUrl}/login";
        const string text =
            "You already have an account with this email address, so no new one was made. Sign in with the password you " +
            "chose before. If you don't remember it, choose \"Forgot password?\" there. If it wasn't you who tried to " +
            "sign up, you can ignore this email.";
        var html = EmailLayout.Render(product, brandColor, "You already have an account", text, "Sign in", link);
        return email.SendAsync(
            new EmailMessage(user.Email!, $"You already have a {product} account", html, TextBody: $"{text} {link}"), ct);
    }

    private static string Encode(string token) => WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));
}
