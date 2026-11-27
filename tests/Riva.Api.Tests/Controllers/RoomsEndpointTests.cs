using System.Net;
using System.Text.Json;
using Xunit;

namespace Riva.Api.Tests.Controllers;

/// <summary>
/// Proves the rooms listing against the migrated database the fixture owns. That database is this class's
/// alone, so it holds exactly the three rooms the migration seeds, which is what makes an exact assertion
/// honest.
/// </summary>
public sealed class RoomsEndpointTests : IClassFixture<RivaApiFixture>
{
    private readonly HttpClient _client;

    public RoomsEndpointTests(RivaApiFixture database)
    {
        _client = database.CreateClient();
    }

    [Fact]
    public async Task Get_rooms_returns_every_room_with_its_identity_and_name()
    {
        var response = await _client.GetAsync("/api/rooms");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);

        var rooms = await ReadRoomsAsync(response);

        // Exactly the seeded rooms, in identity order.
        Assert.Equal(new[] { 1, 2, 3 }, rooms.Select(room => room.Id));
        Assert.Equal(new[] { "Room A", "Room B", "Room C" }, rooms.Select(room => room.Name));
    }

    [Fact]
    public async Task Get_rooms_publishes_only_the_contract_fields()
    {
        var response = await _client.GetAsync("/api/rooms");

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var propertyNames = document
            .RootElement[0]
            .EnumerateObject()
            .Select(property => property.Name)
            .Order(StringComparer.Ordinal)
            .ToArray();

        // A serialised entity would add a "bookings" navigation (or walk a cycle) here.
        Assert.Equal(new[] { "id", "name" }, propertyNames);
    }

    private static async Task<IReadOnlyList<(int Id, string Name)>> ReadRoomsAsync(HttpResponseMessage response)
    {
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        return document
            .RootElement
            .EnumerateArray()
            .Select(room => (room.GetProperty("id").GetInt32(), room.GetProperty("name").GetString()!))
            .ToArray();
    }
}
