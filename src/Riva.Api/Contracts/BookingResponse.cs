namespace Riva.Api.Contracts;

/// <summary>
/// One booking in a day listing. The room is carried as its identity and its name rather than as a
/// navigation, so serialising a booking cannot walk into another entity, and the client can group a flat
/// array by room without a second request. Instants stay <see cref="DateTimeKind.Utc" />, which the JSON
/// serialiser writes as ISO-8601 with a trailing <c>Z</c>.
/// </summary>
public sealed record BookingResponse(
    int Id,
    int RoomId,
    string RoomName,
    string BookerName,
    DateTime StartAt,
    DateTime EndAt);
