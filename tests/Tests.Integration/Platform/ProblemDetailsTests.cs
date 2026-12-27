using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using NetForge.Tests.Integration.Fixtures;
using Shouldly;

namespace NetForge.Tests.Integration.Platform;

/// <summary>The parts of an error that come with its status: what it's called, and where that is defined.</summary>
[Collection(IntegrationCollection.Name)]
public sealed class ProblemDetailsTests(CustomWebApplicationFactory factory)
{
    [Fact]
    public async Task The_type_is_the_standards_and_not_an_address_of_ours()
    {
        var problem = await ProblemAsync(await factory.CreateAuthenticatedClient(permissions: "*")
            .GetAsync("/api/users/nobody", TestContext.Current.CancellationToken), HttpStatusCode.NotFound);

        problem.GetProperty("type").GetString().ShouldStartWith("https://tools.ietf.org/html/rfc9110");
        problem.GetProperty("code").GetString().ShouldBe("NOT_FOUND");
    }

    [Fact]
    public async Task The_title_is_the_name_of_the_status()
    {
        await using var host = factory.WithWebHostBuilder(builder => builder.UseSetting("App:ClientUrl", ""));
        var client = host.CreateClient();

        (await ProblemAsync(await client.PostAsJsonAsync(
                "/api/auth/login", new { email = "nobody@netforge.test", password = "wrong" }, TestContext.Current.CancellationToken),
            HttpStatusCode.Unauthorized)).GetProperty("title").GetString().ShouldBe("Unauthorized");
        (await ProblemAsync(await client.PostAsJsonAsync(
                "/api/auth/forgot-password", new { email = "nobody@netforge.test" }, TestContext.Current.CancellationToken),
            HttpStatusCode.ServiceUnavailable)).GetProperty("title").GetString().ShouldBe("Service Unavailable");
    }

    [Fact]
    public async Task Too_many_requests_is_a_problem_like_the_others_without_a_type()
    {
        await using var host = factory.WithWebHostBuilder(_ => { }); // for a limiter of its own
        var client = host.CreateClient();
        HttpResponseMessage response;
        var sent = 0;
        do response = await client.PostAsJsonAsync("/api/auth/login", new { }, TestContext.Current.CancellationToken);
        while (response.StatusCode != HttpStatusCode.TooManyRequests && ++sent < 20);

        var problem = await ProblemAsync(response, HttpStatusCode.TooManyRequests);
        problem.GetProperty("title").GetString().ShouldBe("Too Many Requests");
        problem.GetProperty("code").GetString().ShouldBe("RATE_LIMITED");
        problem.TryGetProperty("type", out _).ShouldBeFalse();
    }

    private static async Task<JsonElement> ProblemAsync(HttpResponseMessage response, HttpStatusCode status)
    {
        response.StatusCode.ShouldBe(status);
        response.Content.Headers.ContentType!.MediaType.ShouldBe("application/problem+json");
        return await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
    }
}
