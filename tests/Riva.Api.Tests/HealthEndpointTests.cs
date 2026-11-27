using System.Net;
using System.Text.Json;
using Xunit;

namespace Riva.Api.Tests;

public sealed class HealthEndpointTests : IClassFixture<RivaApiFixture>
{
    private readonly HttpClient _client;

    public HealthEndpointTests(RivaApiFixture database)
    {
        _client = database.CreateClient();
    }

    [Fact]
    public async Task Get_health_returns_ok_json()
    {
        var response = await _client.GetAsync("/api/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);

        // The endpoint's contract is one status property and nothing else, so a renamed or added member
        // cannot slip through while the OpenAPI document keeps describing the old shape.
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var properties = document.RootElement.EnumerateObject().ToArray();

        var status = Assert.Single(properties);
        Assert.Equal("status", status.Name);
        Assert.Equal("ok", status.Value.GetString());
    }
}
