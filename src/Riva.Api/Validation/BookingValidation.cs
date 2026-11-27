namespace Riva.Api.Validation;

/// <summary>
/// Either the accepted values or every violation of the request, keyed by the camelCase wire name of the
/// field that caused it. The caller turns the violations into one RFC 7807 validation body.
/// </summary>
public sealed record BookingValidation(
    ValidatedBooking? Booking,
    IReadOnlyDictionary<string, string[]> Errors)
{
    public bool IsValid => Errors.Count == 0;
}
