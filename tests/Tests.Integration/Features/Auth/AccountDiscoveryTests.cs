using System.Net;
using System.Net.Http.Json;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NetForge.Server.Data;
using NetForge.Server.Features.Auth;
using NetForge.Server.Platform.Email;
using NetForge.Tests.Integration.Fixtures;
using Shouldly;

namespace NetForge.Tests.Integration.Features.Auth;

/// <summary>
/// An anonymous visitor can't find out which addresses have an account: signing in, signing up and resetting a
/// password answer the same either way, and an email is sent only after the answer. What the owner of the address
/// needs to know is in that email. Every test has a host of its own, because the rate limit counts per host.
/// </summary>
[Collection(IntegrationCollection.Name)]
public sealed class AccountDiscoveryTests(CustomWebApplicationFactory factory)
{
    private const string Password = CustomWebApplicationFactory.LoginPassword;
    private readonly MailCapture _mail = new();

    [Fact]
    public async Task Signing_in_fails_the_same_way_for_a_wrong_password_an_unknown_address_and_a_locked_account()
    {
        await using var host = Host();
        var known = await CreateUserAsync();
        var locked = await CreateUserAsync(lockedUntil: DateTimeOffset.UtcNow.AddDays(1));
        var passwordless = await CreateUserAsync(password: null);

        var answers = new List<ProblemResponse>();
        foreach (var (email, password) in new[]
        {
            (known.Email!, "Wr0ng-password"), (NewEmail(), Password), (locked.Email!, "Wr0ng-password"), (locked.Email!, Password),
            (passwordless.Email!, Password),
        })
            answers.Add(await RefusedAsync(host, email, password));

        answers.Select(a => (a.Code, a.Detail)).Distinct().ShouldHaveSingleItem().Code.ShouldBe("INVALID_CREDENTIALS");
        answers[0].Detail!.ShouldContain("5 wrong passwords");
        answers[0].Detail!.ShouldContain("15 minutes");
    }

    [Fact]
    public async Task Only_who_knows_the_password_learns_that_the_address_isnt_confirmed_and_guessing_locks_the_account()
    {
        await using var host = Host();
        var user = await CreateUserAsync(confirmed: false);

        (await RefusedAsync(host, user.Email!, Password)).Code.ShouldBe("EMAIL_NOT_CONFIRMED");
        for (var i = 0; i < 5; i++)
            (await RefusedAsync(host, user.Email!, "Wr0ng-password")).Code.ShouldBe("INVALID_CREDENTIALS");
        (await RefusedAsync(host, user.Email!, Password)).Code.ShouldBe("INVALID_CREDENTIALS", "locked by now");
    }

    [Fact]
    public async Task Signing_up_answers_the_same_for_a_taken_address_and_emails_its_owner()
    {
        await using var host = Host();
        var member = await CreateUserAsync();
        var waiting = await CreateUserAsync(confirmed: false);
        var newcomer = NewEmail();

        var answers = new List<string>();
        foreach (var email in new[] { newcomer, member.Email!, member.Email!.ToUpperInvariant(), waiting.Email! })
        {
            var response = await RegisterAsync(host, email, "An0ther-password");
            response.StatusCode.ShouldBe(HttpStatusCode.OK);
            answers.Add(await response.Content.ReadAsStringAsync());
        }
        answers.Distinct().ShouldHaveSingleItem();

        (await _mail.NextToAsync(newcomer)).TextBody!.ShouldContain("/verify-email?");
        (await _mail.NextToAsync(waiting.Email!)).TextBody!.ShouldContain("/reset-password?");
        var note = await _mail.NextToAsync(member.Email!);
        note.Subject.ShouldContain("already have");
        note.TextBody!.ShouldContain($"{CustomWebApplicationFactory.ClientUrl}/login");

        foreach (var user in new[] { member, waiting })
        {
            var stored = await FindAsync(user.Email!);
            stored.PasswordHash.ShouldBe(user.PasswordHash, "nobody replaces somebody else's password by signing up");
            stored.SecurityStamp.ShouldBe(user.SecurityStamp);
        }
    }

    [Fact]
    public async Task An_address_that_somebody_else_signed_up_with_goes_to_whoever_reads_its_mail()
    {
        await using var host = Host();
        var email = NewEmail();
        (await RegisterAsync(host, email, "S0mebody-elses")).StatusCode.ShouldBe(HttpStatusCode.OK);
        await _mail.NextToAsync(email);
        await WithUserAsync(email, (users, user) => users.AddLoginAsync(user, new UserLoginInfo("Microsoft", email, null)));

        (await RegisterAsync(host, email, "The-0wners")).StatusCode.ShouldBe(HttpStatusCode.OK);
        var link = new Uri((await _mail.NextToAsync(email, after: 1)).TextBody!.Split(' ')[^1]);
        await FollowAsync(host, link, password: "Ch0sen-in-the-end");

        (await RefusedAsync(host, email, "S0mebody-elses")).Code.ShouldBe("INVALID_CREDENTIALS");
        (await host.CreateClient().PostAsJsonAsync("/api/auth/login", new LoginRequest(email, "Ch0sen-in-the-end")))
            .StatusCode.ShouldBe(HttpStatusCode.OK, "the link has confirmed the address too");
        (await WithUserAsync(email, (users, user) => users.GetLoginsAsync(user))).ShouldBeEmpty();
    }

    private async Task<T> WithUserAsync<T>(string email, Func<UserManager<AppUser>, AppUser, Task<T>> action)
    {
        using var scope = factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        return await action(users, (await users.FindByEmailAsync(email))!);
    }

    /// <summary>What the client's page behind an emailed link sends.</summary>
    private static async Task FollowAsync(WebApplicationFactory<Program> host, Uri link, string password)
    {
        var query = QueryHelpers.ParseQuery(link.Query);
        var response = link.AbsolutePath == "/verify-email"
            ? await host.CreateClient().PostAsJsonAsync("/api/auth/confirm-email", new ConfirmEmailRequest(query["userId"]!, query["token"]!))
            : await host.CreateClient().PostAsJsonAsync("/api/auth/reset-password", new ResetPasswordRequest(query["email"]!, query["token"]!, password));
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_password_that_breaks_the_rules_is_refused_the_same_way_for_a_taken_address()
    {
        await using var host = Host();
        var member = await CreateUserAsync();

        foreach (var email in new[] { NewEmail(), member.Email! })
        {
            var response = await RegisterAsync(host, email, "nodigitsorcapitals");
            response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
            (await response.Content.ReadAsStringAsync()).ShouldContain("password");
        }
        _mail.SentTo(member.Email).ShouldBeEmpty();
    }

    [Fact]
    public async Task Signing_up_in_the_same_moment_as_somebody_else_answers_as_for_a_taken_address()
    {
        var rival = new Rival(factory.Services);
        await using var host = factory.WithWebHostBuilder(builder =>
        {
            _mail.AddTo(builder);
            builder.ConfigureTestServices(services => services.AddSingleton<IUserValidator<AppUser>>(rival));
        });
        var email = NewEmail();

        (await RegisterAsync(host, email, Password)).StatusCode.ShouldBe(HttpStatusCode.OK);

        rival.UserId.ShouldNotBeNull();
        (await FindAsync(email)).Id.ShouldBe(rival.UserId);
        (await _mail.NextToAsync(email)).TextBody!.ShouldContain("/reset-password?");
    }

    /// <summary>Takes the address right after Identity found it free, before the app has saved its own account.</summary>
    private sealed class Rival(IServiceProvider other) : IUserValidator<AppUser>
    {
        public string? UserId { get; private set; }

        public async Task<IdentityResult> ValidateAsync(UserManager<AppUser> manager, AppUser user)
        {
            using var scope = other.CreateScope();
            var first = new AppUser { UserName = user.Email, Email = user.Email };
            (await scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>().CreateAsync(first, Password)).Succeeded.ShouldBeTrue();
            UserId = first.Id;
            return IdentityResult.Success;
        }
    }

    [Fact]
    public async Task A_reset_link_that_doesnt_work_answers_the_same_whether_or_not_the_account_exists()
    {
        await using var host = Host();
        var user = await CreateUserAsync();
        var token = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes("not a token"));

        var answers = new List<ProblemResponse>();
        foreach (var email in new[] { user.Email!, NewEmail() })
        {
            var response = await host.CreateClient().PostAsJsonAsync("/api/auth/reset-password",
                new ResetPasswordRequest(email, token, "Br4nd-new-password"));
            response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
            answers.Add((await response.Content.ReadFromJsonAsync<ProblemResponse>())!);
        }
        answers.Select(a => (a.Code, a.Detail)).Distinct().ShouldHaveSingleItem();
    }

    [Theory]
    [InlineData("/api/auth/forgot-password")]
    [InlineData("/api/auth/resend-confirmation")]
    [InlineData("/api/auth/register")]
    public async Task The_answer_doesnt_wait_for_the_mail_server_nor_show_that_it_failed(string path)
    {
        var sender = new StuckSender();
        await using var host = factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddSingleton<IEmailSender>(sender)));
        var user = await CreateUserAsync(confirmed: false);

        // The second must not wait for the first one's email either.
        var client = host.CreateClient();
        foreach (var email in new[] { user.Email!, user.Email!, NewEmail() })
            (await client.PostAsJsonAsync(path, new { email, password = Password }).WaitAsync(TimeSpan.FromSeconds(20)))
                .StatusCode.ShouldBe(HttpStatusCode.OK);

        await sender.Reached.WaitAsync(TimeSpan.FromSeconds(10));
        sender.Fail();
        (await client.GetAsync("/health/live")).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    /// <summary>A mail server that takes the message and says nothing until told to fail.</summary>
    private sealed class StuckSender : IEmailSender
    {
        private readonly TaskCompletionSource _reached = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _answer = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task Reached => _reached.Task;
        public void Fail() => _answer.TrySetException(new InvalidOperationException("The mail server is down."));

        public Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
        {
            _reached.TrySetResult();
            return _answer.Task;
        }
    }

    private WebApplicationFactory<Program> Host() => factory.WithWebHostBuilder(_mail.AddTo);

    private static Task<HttpResponseMessage> RegisterAsync(WebApplicationFactory<Program> host, string email, string password) =>
        host.CreateClient().PostAsJsonAsync("/api/auth/register", new RegisterRequest(email, password, "Somebody"));

    private static async Task<ProblemResponse> RefusedAsync(WebApplicationFactory<Program> host, string email, string password)
    {
        var response = await host.CreateClient().PostAsJsonAsync("/api/auth/login", new LoginRequest(email, password));
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        return (await response.Content.ReadFromJsonAsync<ProblemResponse>())!;
    }

    private static string NewEmail() => $"discovery-{Guid.NewGuid():N}@netforge.test";

    private async Task<AppUser> FindAsync(string email)
    {
        using var scope = factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().Users.AsNoTracking().SingleAsync(u => u.Email == email);
    }

    private async Task<AppUser> CreateUserAsync(
        bool confirmed = true, string? password = Password, DateTimeOffset? lockedUntil = null)
    {
        using var scope = factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var email = NewEmail();
        var user = new AppUser { UserName = email, Email = email, EmailConfirmed = confirmed };
        (password is null ? await users.CreateAsync(user) : await users.CreateAsync(user, password)).Succeeded.ShouldBeTrue();
        if (lockedUntil is not null) await users.SetLockoutEndDateAsync(user, lockedUntil);
        return user;
    }
}
