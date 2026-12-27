using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using NetForge.Tests.Integration.Fixtures;
using Shouldly;

namespace NetForge.Tests.Integration.Platform;

/// <summary>What a published app answers where it has no endpoint: the client's addresses get the client, and an
/// address below <c>/api</c> gets an error.</summary>
[Collection(IntegrationCollection.Name)]
public sealed class UnknownAddressTests : IDisposable
{
    private const string StartPage = "<title>The client</title>";

    private readonly string _webRoot = Directory.CreateTempSubdirectory("netforge-test-web-").FullName;
    private readonly WebApplicationFactory<Program> _host;

    public UnknownAddressTests(CustomWebApplicationFactory factory) =>
        _host = factory.WithWebHostBuilder(builder => builder
            .UseWebRoot(_webRoot)
            // Until it's published, an app has one more route: MapStaticAssets looks for files that changed since the build.
            .UseSetting("ReloadStaticAssetsAtRuntime", "false"));

    [Theory]
    [InlineData("GET", "/api/nope")]
    [InlineData("GET", "/API/nope/at/all.json")]
    [InlineData("GET", "/api")]
    [InlineData("POST", "/api/nope")]
    [InlineData("DELETE", "/api/users/one/two/three")]
    public async Task Below_api_it_is_a_not_found_problem(string method, string address)
    {
        Publish("index.html");

        var response = await SendAsync(method, address);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        response.Content.Headers.ContentType!.MediaType.ShouldBe("application/problem+json");
        (await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken))
            .GetProperty("code").GetString().ShouldBe("NOT_FOUND");
    }

    [Theory]
    [InlineData("DELETE", "/api/auth/login", HttpStatusCode.MethodNotAllowed)]
    [InlineData("GET", "/api/auth/login", HttpStatusCode.MethodNotAllowed)]
    [InlineData("GET", "/api/auth/public-config", HttpStatusCode.OK)]
    [InlineData("GET", "/health/live", HttpStatusCode.OK)]
    public async Task Addresses_that_exist_answer_for_themselves(string method, string address, HttpStatusCode status)
    {
        Publish("index.html");

        (await SendAsync(method, address)).StatusCode.ShouldBe(status);
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/login")]
    [InlineData("/apiary/bees")]
    [InlineData("/admin/users")]
    public async Task The_clients_addresses_get_its_start_page(string address)
    {
        Publish("index.html");

        var response = await SendAsync("GET", address);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).ShouldBe(StartPage);
    }


    public void Dispose()
    {
        _host.Dispose();
        Directory.Delete(_webRoot, recursive: true);
    }

    private void Publish(string page)
    {
        var file = Path.Combine(_webRoot, page);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, StartPage);
    }

    private Task<HttpResponseMessage> SendAsync(string method, string address) =>
        _host.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false })
            .SendAsync(new HttpRequestMessage(new HttpMethod(method), address), TestContext.Current.CancellationToken);
}
