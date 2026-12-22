using System.Net;
using System.Net.Http.Json;
using System.Text;
using NetForge.Server.Features.Users;
using NetForge.Tests.Integration.Fixtures;
using Shouldly;

namespace NetForge.Tests.Integration.Platform;

/// <summary>
/// A request minimal APIs can't bind still answers in RFC 7807. Left to the framework it is a 400 with an
/// empty body — nothing to say what was wrong, and no traceId to find it by.
/// </summary>
[Collection(IntegrationCollection.Name)]
public sealed class MalformedRequestTests(CustomWebApplicationFactory factory)
{
    [Fact]
    public async Task An_unreadable_body_is_a_400_problem_with_a_reason_and_a_trace_id()
    {
        var client = factory.CreateAuthenticatedClient(permissions: UserPermissions.Create);

        var response = await client.PostAsync("/api/users",
            new StringContent("{ \"email\": ", Encoding.UTF8, "application/json"));

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var problem = await response.Content.ReadFromJsonAsync<ProblemResponse>();
        problem!.Code.ShouldBe("MALFORMED_REQUEST");
        problem.Detail.ShouldNotBeNullOrWhiteSpace();
        problem.TraceId.ShouldNotBeNullOrWhiteSpace();
    }
}
