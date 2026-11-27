using System.Globalization;
using System.Text.RegularExpressions;
using Riva.Api.Contracts;

namespace Riva.Api.Validation;

/// <summary>
/// Validates a create-booking request before anything reaches the database. Every rule here mirrors one the
/// schema already enforces — except the control-character rule, which SQLite has no constraint for — so
/// validating first is what keeps a violating request a 400 with field errors instead of a 500 raised by a
/// failed INSERT. The UTC day rule and the offset normalisation run in the settled order: normalise, then
/// validate, so an offset-bearing instant is judged by the UTC day it actually falls in.
/// </summary>
public static class CreateBookingValidator
{
    /// <summary>The wire name of the booker name, and the key its errors are reported under.</summary>
    public const string BookerNameField = "bookerName";

    /// <summary>The wire name of the room identity, and the key its errors are reported under.</summary>
    public const string RoomIdField = "roomId";

    /// <summary>The wire name of the start instant, and the key its errors are reported under.</summary>
    public const string StartAtField = "startAt";

    /// <summary>The wire name of the end instant, and the key its errors are reported under.</summary>
    public const string EndAtField = "endAt";

    /// <summary>Matches the schema's <c>CK_Bookings_BookerName_MaxLength</c> constraint.</summary>
    private const int BookerNameMaximumLength = 140;

    /// <summary>
    /// The accepted wire format: an ISO-8601 date and time, at most seven fractional digits (the most a
    /// <see cref="DateTime" /> can carry), and an explicit UTC offset — either <c>Z</c> or <c>+hh:mm</c> /
    /// <c>-hh:mm</c>. Identical to how the API writes its own instants, so it is case-sensitive.
    /// </summary>
    private static readonly Regex WireInstantPattern = new(
        @"^[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}(?:\.[0-9]{1,7})?(?:Z|[+-][0-9]{2}:[0-9]{2})$",
        RegexOptions.CultureInvariant);

    /// <summary>
    /// Checks the whole request, collecting every violation instead of stopping at the first one, and
    /// returns the normalised values only when there is nothing to report.
    /// </summary>
    public static BookingValidation Validate(CreateBookingRequest request)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);

        var bookerName = ValidateBookerName(request.BookerName, errors);

        if (request.RoomId is null)
        {
            errors[RoomIdField] = ["The room identity is required."];
        }

        var hasStartAt = TryParseInstant(request.StartAt, StartAtField, "start", errors, out var startAt);
        var hasEndAt = TryParseInstant(request.EndAt, EndAtField, "end", errors, out var endAt);

        // The interval rules need both instants; a missing one is already reported above, and comparing
        // against a default value would only invent a second, misleading violation.
        if (hasStartAt && hasEndAt)
        {
            ValidateInterval(startAt, endAt, errors);
        }

        return errors.Count == 0
            && bookerName is not null
            && request.RoomId is int roomId
            && hasStartAt
            && hasEndAt
            ? new BookingValidation(new ValidatedBooking(roomId, bookerName, startAt, endAt), errors)
            : new BookingValidation(Booking: null, errors);
    }

    /// <summary>
    /// Returns the booker name as it will be stored, or null when it is unusable. The blank test trims the
    /// same Unicode White_Space set the schema's <c>CK_Bookings_BookerName_NotBlank</c> constraint trims;
    /// the control-character test looks at the value as submitted, because trimming a leading tab is not
    /// permission to keep the rest.
    /// </summary>
    private static string? ValidateBookerName(string? bookerName, Dictionary<string, string[]> errors)
    {
        if (string.IsNullOrWhiteSpace(bookerName))
        {
            errors[BookerNameField] = ["The booker name is required and cannot be blank."];

            return null;
        }

        if (bookerName.Any(char.IsControl))
        {
            errors[BookerNameField] = ["The booker name cannot contain control characters."];

            return null;
        }

        var trimmed = bookerName.Trim();

        // Counted in UTF-16 code units, which is never looser than the schema's length() (code points), so
        // a name the API accepts is always one the database accepts too.
        if (trimmed.Length > BookerNameMaximumLength)
        {
            errors[BookerNameField] =
            [
                $"The booker name must be at most {BookerNameMaximumLength} characters long.",
            ];

            return null;
        }

        return trimmed;
    }

    /// <summary>
    /// Parses one wire instant and normalises it to UTC. A value without an offset is rejected rather than
    /// read under the host's zone: the product rule is UTC throughout, and a zone-less time means the
    /// client and the server disagree about what it denotes.
    /// </summary>
    private static bool TryParseInstant(
        string? wireValue,
        string field,
        string label,
        Dictionary<string, string[]> errors,
        out DateTime utc)
    {
        utc = default;

        if (string.IsNullOrWhiteSpace(wireValue))
        {
            errors[field] = [$"The {label} time is required."];

            return false;
        }

        if (!WireInstantPattern.IsMatch(wireValue)
            || !DateTimeOffset.TryParse(
                wireValue,
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var parsed))
        {
            errors[field] =
            [
                $"The {label} time must be an ISO-8601 instant carrying a UTC offset that is representable "
                + "in UTC, for example 2030-06-01T10:00:00Z.",
            ];

            return false;
        }

        utc = parsed.UtcDateTime;

        return true;
    }

    /// <summary>
    /// Applies the interval rules to two UTC instants: the end must be strictly after the start, and the
    /// booking must stay inside the UTC day its start falls in. Ending exactly at the next midnight is
    /// inside that day (the day is half-open), ending one tick later is not.
    /// </summary>
    private static void ValidateInterval(DateTime startAt, DateTime endAt, Dictionary<string, string[]> errors)
    {
        if (endAt <= startAt)
        {
            errors[EndAtField] = ["The end time must be after the start time."];

            return;
        }

        var day = DateOnly.FromDateTime(startAt);

        // The last representable day has no next midnight; nothing can end after its own last instant.
        var dayEnd = day == DateOnly.MaxValue
            ? DateTime.MaxValue
            : day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc).AddDays(1);

        if (endAt > dayEnd)
        {
            errors[EndAtField] =
            [
                "The booking must end by "
                + string.Create(
                    CultureInfo.InvariantCulture,
                    $"{dayEnd:yyyy-MM-dd'T'HH:mm:ss}Z")
                + ", the end of the UTC day its start time falls in.",
            ];
        }
    }
}
