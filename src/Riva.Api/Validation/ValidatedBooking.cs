namespace Riva.Api.Validation;

/// <summary>
/// A create-booking request that passed every rule, with its instants already normalised to UTC and its
/// booker name trimmed, so the entity is built from values the schema's constraints also accept.
/// </summary>
public sealed record ValidatedBooking(int RoomId, string BookerName, DateTime StartAt, DateTime EndAt);
