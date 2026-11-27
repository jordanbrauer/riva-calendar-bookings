namespace Riva.Api.Contracts;

/// <summary>
/// The booking that blocks a requested interval, carried in the <c>booking</c> member of a
/// <c>booking_conflict</c> problem. It holds exactly what a client needs to say which slot is taken — the
/// room, its identity and the interval — and nothing about the rejected request, so the caller can show the
/// blocking booking without re-reading the day. Instants stay <see cref="DateTimeKind.Utc" />, which the
/// JSON serialiser writes as ISO-8601 with a trailing <c>Z</c>.
/// </summary>
public sealed record BookingConflictDetails(
    int Id,
    int RoomId,
    string RoomName,
    DateTime StartAt,
    DateTime EndAt);
