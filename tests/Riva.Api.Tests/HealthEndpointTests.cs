using System.Net;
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
    }
}
