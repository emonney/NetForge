using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using NetForge.Server.Features.Auth;
using NetForge.Server.Platform;
using NSubstitute;
using Shouldly;

namespace NetForge.Tests.Unit.Features.Auth;

public sealed class AuthUrlsTests
{
    [Theory]
    [InlineData("https://app.example.com", "*", "Production", true)]
    [InlineData("", "app.example.com", "Production", true)]
    [InlineData("", "app.example.com;*.example.org", "Production", true)]
    [InlineData(null, "*", "Development", true)]
    [InlineData("", "*", "Production", false)]
    [InlineData(" ", "", "Production", false)]
    [InlineData(null, null, "Staging", false)]
    [InlineData("", "app.example.com; *", "Production", false)]
    [InlineData("", "0.0.0.0", "Production", false)]
    public void An_app_knows_its_address_when_its_configuration_names_it(string? clientUrl, string? allowedHosts, string environment, bool knows)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection([new("AllowedHosts", allowedHosts)]).Build();
        var host = Substitute.For<IHostEnvironment>();
        host.EnvironmentName.Returns(environment);

        AuthUrls.CanLinkFromEmails(new AppOptions { ClientUrl = clientUrl }, configuration, host).ShouldBe(knows);
    }

    [Theory]
    [InlineData("/", true)]
    [InlineData("/orders/12?tab=a#b", true)]
    [InlineData("/a//b", true)]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("orders/12", false)]
    [InlineData("~/orders", false)]
    [InlineData("//elsewhere.test", false)]
    [InlineData("/\\elsewhere.test", false)]
    [InlineData("/\t/elsewhere.test", false)]
    [InlineData("https://elsewhere.test", false)]
    [InlineData("javascript:alert(1)", false)]
    public void Only_a_path_in_this_app_counts_as_one(string? url, bool isPath)
    {
        AuthUrls.AppPath(url).ShouldBe(isPath ? url : null);
        AuthUrls.SafeReturnPath(url).ShouldBe(isPath ? url : "/");
    }
}
