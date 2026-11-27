namespace Riva.Api.Contracts;

/// <summary>
/// The body of a create-booking request. Every member is nullable because an absent field and a null one
/// are the same violation ("this request did not say"), and the response must name each of them. The
/// instants are strings rather than <see cref="DateTimeOffset" /> on purpose: the wire format is ISO-8601
/// with an explicit UTC offset, and parsing them explicitly is what lets the endpoint answer one body
/// holding every violation (a framework parse failure would abort at the first malformed value) and reject
/// a time that carries no offset at all instead of silently reading it as the host's local time.
/// </summary>
public sealed record CreateBookingRequest(string? BookerName, int? RoomId, string? StartAt, string? EndAt);
