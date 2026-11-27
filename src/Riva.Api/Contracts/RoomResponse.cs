namespace Riva.Api.Contracts;

/// <summary>
/// A room as the API exposes it: the identity a booking refers to and the display name the schedule shows.
/// A record of two primitives instead of the entity, so a response can never walk into a navigation.
/// </summary>
public sealed record RoomResponse(int Id, string Name);
