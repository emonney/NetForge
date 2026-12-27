using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NetForge.Server.Data;
using NetForge.Server.Features.Auth;
using NetForge.Server.Features.Users;
using NetForge.Server.Platform.MultiTenancy;
using NetForge.Tests.Integration.Fixtures;
using Shouldly;

namespace NetForge.Tests.Integration.Features.Auth;

/// <summary>
/// Links in emails start with the app's own address, which only its configuration knows. An app without one says
/// so before it looks anything up or changes anything.
/// </summary>
[Collection(IntegrationCollection.Name)]
public sealed class EmailedLinkAddressTests(CustomWebApplicationFactory factory)
{
    private readonly MailCapture _mail = new();

    [Theory]
    [InlineData("/api/auth/forgot-password")]
    [InlineData("/api/auth/resend-confirmation")]
    public async Task Without_an_address_the_answer_is_the_same_whether_or_not_the_account_exists(string path)
    {
        await using var host = Host(clientUrl: "", allowedHosts: "*");
        var user = await CreateUserAsync();
        var client = host.CreateClient();
        string[] emails = [user.Email!, $"nobody-{Guid.NewGuid():N}@netforge.test"];

        foreach (var email in emails)
            await ShouldNameTheMissingAddressAsync(await client.PostAsJsonAsync(path, new { email }));

        _mail.SentTo(emails).ShouldBeEmpty();
    }

    [Fact]
    public async Task Without_an_address_signing_up_or_inviting_leaves_no_account_behind()
    {
        await using var host = Host(clientUrl: "", allowedHosts: "*");
        var email = NewEmail();

        await ShouldNameTheMissingAddressAsync(await host.CreateClient().PostAsJsonAsync("/api/auth/register",
            new RegisterRequest(email, CustomWebApplicationFactory.LoginPassword, "Newcomer")));
        await ShouldNameTheMissingAddressAsync(await AdminOf(host).PostAsJsonAsync("/api/users", new { email, sendInvite = true }));

        _mail.SentTo(email).ShouldBeEmpty();
        (await FindAsync(email)).ShouldBeNull();

        // A user who gets a password from the administrator needs no email.
        (await AdminOf(host).PostAsJsonAsync("/api/users", new { email, sendInvite = true, password = CustomWebApplicationFactory.LoginPassword }))
            .StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Without_an_address_an_administrator_signs_nobody_out_for_a_reset_link_that_can_not_be_sent()
    {
        await using var host = Host(clientUrl: "", allowedHosts: "*");
        var user = await CreateUserAsync();

        await ShouldNameTheMissingAddressAsync(await AdminOf(host).PostAsync($"/api/users/{user.Id}/send-password-reset", null));
        await ShouldNameTheMissingAddressAsync(await AdminOf(host).PostAsync($"/api/users/{user.Id}/resend-confirmation", null));

        _mail.SentTo(user.Email).ShouldBeEmpty();
        (await FindAsync(user.Email!))!.SecurityStamp.ShouldBe(user.SecurityStamp);
    }

    [Fact]
    public async Task When_the_invitation_cant_be_sent_no_user_is_left_and_inviting_again_works()
    {
        await using var host = Host(clientUrl: "https://app.example.com", allowedHosts: "*");
        var email = NewEmail();

        _mail.Down = true;
        (await AdminOf(host).PostAsJsonAsync("/api/users", new { email, sendInvite = true })).StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
        (await FindAsync(email)).ShouldBeNull();

        _mail.Down = false;
        (await AdminOf(host).PostAsJsonAsync("/api/users", new { email, sendInvite = true })).StatusCode.ShouldBe(HttpStatusCode.Created);
        _mail.SentTo(email).ShouldHaveSingleItem();
    }


    [Fact]
    public async Task With_named_hosts_the_link_goes_to_the_one_the_request_came_in_on()
    {
        await using var host = Host(clientUrl: "", allowedHosts: "app.example.com");
        var user = await CreateUserAsync();

        (await ClientOn(host, "elsewhere.test").PostAsJsonAsync("/api/auth/forgot-password", new { user.Email }))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        _mail.SentTo(user.Email).ShouldBeEmpty();

        (await ClientOn(host, "app.example.com").PostAsJsonAsync("/api/auth/forgot-password", new { user.Email }))
            .StatusCode.ShouldBe(HttpStatusCode.OK);
        (await _mail.NextToAsync(user.Email!)).TextBody!.ShouldContain("https://app.example.com/reset-password?");
    }

    [Fact]
    public async Task A_configured_address_is_the_one_in_the_link_whatever_the_request_says()
    {
        await using var host = Host(clientUrl: "https://app.example.com/", allowedHosts: "*");
        var user = await CreateUserAsync();

        (await ClientOn(host, "elsewhere.test").PostAsJsonAsync("/api/auth/forgot-password", new { user.Email }))
            .StatusCode.ShouldBe(HttpStatusCode.OK);

        var mail = await _mail.NextToAsync(user.Email!);
        mail.TextBody!.ShouldContain("https://app.example.com/reset-password?");
        mail.HtmlBody.ShouldNotContain("elsewhere.test");
    }

    private WebApplicationFactory<Program> Host(string clientUrl, string allowedHosts) => factory.WithWebHostBuilder(builder =>
    {
        builder.UseSetting("App:ClientUrl", clientUrl);
        builder.UseSetting("AllowedHosts", allowedHosts);
        _mail.AddTo(builder);
    });

    private static HttpClient ClientOn(WebApplicationFactory<Program> host, string hostName) =>
        host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri($"https://{hostName}/") });

    private static HttpClient AdminOf(WebApplicationFactory<Program> host)
    {
        var client = host.CreateClient();
        client.DefaultRequestHeaders.Add(TestAuthHandler.UserIdHeader, "test-admin");
        client.DefaultRequestHeaders.Add(TestAuthHandler.PermissionsHeader, "*");
        return client;
    }

    private static async Task ShouldNameTheMissingAddressAsync(HttpResponseMessage response)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        var problem = (await response.Content.ReadFromJsonAsync<ProblemResponse>())!;
        problem.Code.ShouldBe("APP_ADDRESS_MISSING");
        problem.Detail!.ShouldContain("App:ClientUrl");
    }

    private static string NewEmail() => $"address-{Guid.NewGuid():N}@netforge.test";

    private async Task<AppUser?> FindAsync(string email)
    {
        using var scope = factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().Users.AsNoTracking().SingleOrDefaultAsync(u => u.Email == email);
    }

    private async Task<AppUser> CreateUserAsync()
    {
        using var scope = factory.Services.CreateScope();
        var email = NewEmail();
        var user = new AppUser { UserName = email, Email = email };
        (await scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>().CreateAsync(user)).Succeeded.ShouldBeTrue();
        return user;
    }
}
