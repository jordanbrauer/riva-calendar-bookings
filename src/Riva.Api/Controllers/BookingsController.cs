using System.Data;
using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Riva.Api.Contracts;
using Riva.Api.Data;
using Riva.Api.Models;
using Riva.Api.Validation;

namespace Riva.Api.Controllers;

/// <summary>
/// Reads the bookings of one UTC day, creates new ones and cancels existing ones. The day window is a backend
/// concern: the client asks for a calendar date and gets one flat array for it, which it groups by room. Only
/// active bookings are listed, and the order is deterministic (room, then start) so the schedule never
/// reshuffles between requests. Creation validates the whole request before touching the database and answers
/// one RFC 7807 body holding every violation, so the client never has to string-match prose and never sees a
/// constraint failure from SQLite as a 500. A request for time the room already holds is a 409 whose body
/// names the booking that blocks it; overlap is judged over half-open intervals, so adjacent bookings are
/// legal. The check and the insert of one creation run inside a single serializable transaction, which SQLite
/// starts as a write transaction, so two requests arriving together cannot both pass the check: the second
/// one waits, then sees the row the first one committed and answers the same 409. Cancellation is a soft
/// cancel: the row keeps what was booked and records when it was cancelled, which is what releases the slot —
/// the listing and the overlap check both ignore cancelled rows.
/// </summary>
[ApiController]
[Route("api/bookings")]
public sealed class BookingsController(BookingDbContext context) : ControllerBase
{
    private const string DateParameterName = "date";
    private const string DateParameterFormat = "yyyy-MM-dd";

    /// <summary>The <see cref="ProblemDetails" /> extension member that carries the machine-readable code.</summary>
    private const string ErrorCodeExtensionName = "code";

    /// <summary>Raised when the request itself is unusable, whatever the database holds.</summary>
    private const string ValidationFailedErrorCode = "validation_failed";

    /// <summary>Raised when a well-formed request names a room that does not exist.</summary>
    private const string RoomNotFoundErrorCode = "room_not_found";

    /// <summary>Raised when the requested interval overlaps one an active booking already holds.</summary>
    private const string BookingConflictErrorCode = "booking_conflict";

    /// <summary>Raised when a booking identity does not exist.</summary>
    private const string BookingNotFoundErrorCode = "booking_not_found";

    /// <summary>Raised when a booking is already cancelled, so there is no active slot left to release.</summary>
    private const string AlreadyCancelledErrorCode = "already_cancelled";

    /// <summary>Raised when another writer held the database's write lock for longer than we wait.</summary>
    private const string DatabaseBusyErrorCode = "database_busy";

    /// <summary>Seconds a client is asked to wait before retrying a <see cref="DatabaseBusyErrorCode" />.</summary>
    private const string DatabaseBusyRetryAfterSeconds = "1";

    /// <summary>The media type every problem response is written with (RFC 7807).</summary>
    private const string ProblemContentType = "application/problem+json";

    /// <summary>SQLite's <c>SQLITE_BUSY</c>: the database is locked by another connection.</summary>
    private const int SqliteBusyResultCode = 5;

    /// <summary>SQLite's <c>SQLITE_LOCKED</c>: the table is locked by another connection in this process.</summary>
    private const int SqliteLockedResultCode = 6;

    /// <summary>The <see cref="ProblemDetails" /> extension member carrying the blocking booking.</summary>
    private const string BlockingBookingExtensionName = "booking";

    /// <summary>
    /// Lists the active bookings that start on one UTC calendar date. The day is read from the required
    /// <c>date</c> query parameter as <c>yyyy-MM-dd</c> and nothing else, so the value cannot be read under
    /// the request's culture; a missing or unusable value answers 400 with the framework's validation
    /// problem body and never degrades into an unfiltered list. Cancelled bookings are omitted, and the
    /// order is room then start, so the schedule does not reshuffle between requests.
    /// </summary>
    /// <param name="date">The UTC calendar date to list, in <c>yyyy-MM-dd</c> format. Required.</param>
    /// <param name="cancellationToken">Aborts the database read when the request is aborted.</param>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<BookingResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(
        StatusCodes.Status400BadRequest,
        ProblemContentType)]
    public async Task<ActionResult<IReadOnlyList<BookingResponse>>> GetDay(
        [FromQuery(Name = DateParameterName)] string? date,
        CancellationToken cancellationToken)
    {
        if (!TryParseDay(date, out var day))
        {
            // The error path queries nothing: a missing or unusable date must never degrade into an
            // unfiltered booking list.
            return ValidationProblem(ModelState);
        }

        var (dayStart, dayEnd) = UtcDayWindow(day);

        // A booking belongs to the day its start falls in, so one that begins before midnight and ends
        // after it is listed once, on the day it starts.
        var bookings = await context
            .Bookings
            .AsNoTracking()
            .Where(booking =>
                booking.CancelledAt == null && booking.StartAt >= dayStart && booking.StartAt < dayEnd)
            .OrderBy(booking => booking.RoomId)
            .ThenBy(booking => booking.StartAt)
            .ThenBy(booking => booking.Id)
            .Select(booking => new BookingResponse(
                booking.Id,
                booking.RoomId,
                booking.Room.Name,
                booking.BookerName,
                booking.StartAt,
                booking.EndAt))
            .ToListAsync(cancellationToken);

        return Ok(bookings);
    }

    /// <summary>
    /// Creates one booking and answers 201 with the stored row. The body is validated before anything is
    /// written, and every violation is answered together in one RFC 7807 body whose <c>code</c> extension is
    /// <c>validation_failed</c>. OpenAPI cannot express the cross-field rules, so they are stated here: the
    /// instants must be ISO-8601 with an explicit UTC offset, <c>endAt</c> must be later than <c>startAt</c>,
    /// and both must fall on the same UTC calendar day. A room the database does not hold answers 404
    /// (<c>room_not_found</c>); an interval that overlaps an active booking answers 409
    /// (<c>booking_conflict</c>) with a <c>booking</c> extension naming the row that holds the time; and a
    /// write lock that could not be outwaited answers 503 (<c>database_busy</c>) with <c>Retry-After</c>.
    /// </summary>
    [HttpPost]
    [ProducesResponseType<BookingResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(
        StatusCodes.Status400BadRequest,
        ProblemContentType)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, ProblemContentType)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, ProblemContentType)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable, ProblemContentType)]
    public async Task<ActionResult<BookingResponse>> Create(
        [FromBody] CreateBookingRequest request,
        CancellationToken cancellationToken)
    {
        var validation = CreateBookingValidator.Validate(request);

        if (!validation.IsValid)
        {
            // No query and no INSERT: every rule below is also a schema constraint, so an invalid payload
            // that reached SQLite would surface as a 500 instead of the 400 this returns.
            return ValidationFailure(validation.Errors);
        }

        var validatedBooking = validation.Booking!;

        // The room lookup stays outside the transaction: it reads a row that never changes after the seed,
        // so it needs no lock, and an unknown room is answered without opening a write transaction.
        var roomName = await context
            .Rooms
            .AsNoTracking()
            .Where(room => room.Id == validatedBooking.RoomId)
            .Select(room => room.Name)
            .SingleOrDefaultAsync(cancellationToken);

        if (roomName is null)
        {
            return RoomNotFound(validatedBooking.RoomId);
        }

        try
        {
            return await CreateInSerializableTransactionAsync(validatedBooking, roomName, cancellationToken);
        }
        catch (Exception exception) when (IsDatabaseBusy(exception))
        {
            // Overlapping requests never land here: the transaction serialises them and the loser sees the
            // winner's row. This is some other writer holding SQLite's single write lock for longer than the
            // connection waits (see SqliteBusyTimeoutInterceptor), which leaves the outcome of this request
            // unknown. That is neither a conflict nor a bug in the request, so it answers 503 with a retry
            // hint rather than the 500 an uncaught SqliteException would become.
            return DatabaseBusy();
        }
    }

    /// <summary>
    /// Runs the overlap check and the insert inside one serializable transaction, which Microsoft.Data.Sqlite
    /// starts as <c>BEGIN IMMEDIATE</c>: the write lock is taken before the check reads anything and held
    /// until the commit, so no other request can insert between the check and the insert. A concurrent
    /// request waits for that commit and then finds the row in its own check, which is what turns the racing
    /// pair into one 201 and one 409 instead of two 201s or a constraint violation.
    /// </summary>
    private async Task<ActionResult<BookingResponse>> CreateInSerializableTransactionAsync(
        ValidatedBooking validatedBooking,
        string roomName,
        CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(
            IsolationLevel.Serializable,
            cancellationToken);

        // The overlap check runs before the entity is built and added, so a rejected request never reaches
        // the INSERT. That also keeps the schema's partial unique index from turning an equal start instant
        // in the same room into a 500: two intervals that begin together overlap under this predicate.
        var blockingBooking = await FindBlockingBookingAsync(validatedBooking, cancellationToken);

        if (blockingBooking is not null)
        {
            // Disposing the transaction rolls it back; the check wrote nothing to keep.
            return BookingConflict(blockingBooking);
        }

        var booking = new Booking
        {
            RoomId = validatedBooking.RoomId,
            BookerName = validatedBooking.BookerName,
            StartAt = validatedBooking.StartAt,
            EndAt = validatedBooking.EndAt,
        };

        context.Bookings.Add(booking);
        await context.SaveChangesAsync(cancellationToken);

        // The row is only visible to other requests once this commits, so nothing reads a booking that a
        // failed commit rolled back.
        await transaction.CommitAsync(cancellationToken);

        var response = new BookingResponse(
            booking.Id,
            booking.RoomId,
            roomName,
            booking.BookerName,
            booking.StartAt,
            booking.EndAt);

        // The created booking is addressable by its identity, which is also the URI that cancels it.
        var location = string.Create(CultureInfo.InvariantCulture, $"/api/bookings/{booking.Id}");

        return Created(location, response);
    }

    /// <summary>
    /// Cancels one booking without deleting it: the row keeps what was booked and records when it was
    /// cancelled, and the slot becomes bookable again because both the listing and the overlap check ignore
    /// cancelled rows. Cancellation is terminal — nothing in this API clears <see cref="Booking.CancelledAt" />
    /// — so a booking that is already cancelled answers 409 instead of reporting a success that released
    /// nothing, and an identity the database does not hold answers 404. Neither refusal changes a row.
    /// </summary>
    /// <param name="id">The identity of the booking to cancel.</param>
    /// <param name="cancellationToken">Aborts the database work when the request is aborted.</param>
    [HttpDelete("{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, ProblemContentType)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, ProblemContentType)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable, ProblemContentType)]
    public async Task<IActionResult> Cancel(int id, CancellationToken cancellationToken)
    {
        var cancelledAt = DateTime.UtcNow;

        int cancelledCount;
        try
        {
            // The whole state change is one conditional UPDATE, and SQLite applies it atomically: the row is
            // either stamped or not matched at all. So two requests for one booking cannot both report
            // success, the second cannot overwrite the timestamp the first stored, and a cancelled row is
            // never touched again. No other column is named, so the start, end, room and booker name survive
            // by construction rather than by copying them back.
            cancelledCount = await context
                .Bookings
                .Where(booking => booking.Id == id && booking.CancelledAt == null)
                .ExecuteUpdateAsync(
                    setters => setters.SetProperty(booking => booking.CancelledAt, cancelledAt),
                    cancellationToken);
        }
        catch (Exception exception) when (IsDatabaseBusy(exception))
        {
            // Same stance as creation: a lock we could not outwait leaves the outcome unknown, which is a
            // retryable outage rather than an error in the request.
            return DatabaseBusy();
        }

        if (cancelledCount == 1)
        {
            return NoContent();
        }

        // Nothing was stamped, so the identity is either unknown or already cancelled. This read is what
        // tells the two apart, and it changes nothing.
        var isKnown = await context
            .Bookings
            .AsNoTracking()
            .AnyAsync(booking => booking.Id == id, cancellationToken);

        return isKnown ? AlreadyCancelled(id) : BookingNotFound(id);
    }

    /// <summary>
    /// The half-open window <c>[start, end)</c> of one UTC calendar day, both ends stated as UTC instants.
    /// Every day ends at its next midnight except the last representable one, which has none and so ends at
    /// <see cref="DateTime.MaxValue" />. That value is specified as UTC on purpose: a bare
    /// <see cref="DateTime.MaxValue" /> is <see cref="DateTimeKind.Unspecified" />, and the UTC value
    /// converter rewrites an unspecified instant against the host zone, which shortens the window on hosts
    /// east of UTC until bookings that start late on <c>9999-12-31</c> fall outside it. Nothing is lost by
    /// the exclusive bound: a start at <see cref="DateTime.MaxValue" /> could not carry a later end.
    /// </summary>
    internal static (DateTime Start, DateTime EndExclusive) UtcDayWindow(DateOnly day)
    {
        var start = day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);

        var endExclusive = day == DateOnly.MaxValue
            ? DateTime.SpecifyKind(DateTime.MaxValue, DateTimeKind.Utc)
            : start.AddDays(1);

        return (start, endExclusive);
    }

    /// <summary>
    /// Accepts one calendar date in <c>yyyy-MM-dd</c> and nothing else, so the value cannot be read under
    /// the request's culture (<c>03/02/2026</c> means different days on different hosts).
    /// </summary>
    private bool TryParseDay(string? date, out DateOnly day)
    {
        if (string.IsNullOrWhiteSpace(date))
        {
            day = default;
            ModelState.AddModelError(
                DateParameterName,
                $"The {DateParameterName} query parameter is required, in {DateParameterFormat} format.");

            return false;
        }

        if (!DateOnly.TryParseExact(
                date,
                DateParameterFormat,
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out day))
        {
            ModelState.AddModelError(
                DateParameterName,
                $"The {DateParameterName} query parameter must be a calendar date in {DateParameterFormat} "
                + $"format; '{date}' is not.");

            return false;
        }

        return true;
    }

    /// <summary>
    /// Answers every violation of one request in a single RFC 7807 body, keyed by the camelCase wire name
    /// of the offending field, and tagged with the machine-readable error code the client switches on. The
    /// framework's own factory builds the envelope (type, title, traceId), so this cannot drift from the
    /// 400 the query side returns.
    /// </summary>
    private ActionResult ValidationFailure(IReadOnlyDictionary<string, string[]> errors)
    {
        foreach (var (field, messages) in errors)
        {
            foreach (var message in messages)
            {
                ModelState.AddModelError(field, message);
            }
        }

        var problem = ProblemDetailsFactory.CreateValidationProblemDetails(
            HttpContext,
            ModelState,
            statusCode: StatusCodes.Status400BadRequest);
        problem.Extensions[ErrorCodeExtensionName] = ValidationFailedErrorCode;

        return ValidationProblem(problem);
    }

    /// <summary>
    /// Finds the active booking whose interval the requested one overlaps, or null when the room is free for
    /// it. Intervals are half-open — <c>[startAt, endAt)</c> — so a booking that ends exactly when the
    /// requested one starts does not overlap it, while an identical start instant does. Cancelled rows hold
    /// no time and never block. When the table holds more than one blocker (reachable only by writing rows
    /// around this endpoint) the earliest start, then the lowest identity, is reported, so one request always
    /// names the same booking.
    /// </summary>
    private Task<BookingConflictDetails?> FindBlockingBookingAsync(
        ValidatedBooking requested,
        CancellationToken cancellationToken)
    {
        return context
            .Bookings
            .AsNoTracking()
            .Where(booking =>
                booking.RoomId == requested.RoomId
                && booking.CancelledAt == null
                && booking.StartAt < requested.EndAt
                && requested.StartAt < booking.EndAt)
            .OrderBy(booking => booking.StartAt)
            .ThenBy(booking => booking.Id)
            .Select(booking => new BookingConflictDetails(
                booking.Id,
                booking.RoomId,
                booking.Room.Name,
                booking.StartAt,
                booking.EndAt))
            .FirstOrDefaultAsync(cancellationToken);
    }

    /// <summary>
    /// Answers a request for time the room already holds. The payload itself was valid, so this is a conflict
    /// with current state rather than a field error; the body names the blocking booking so the client can
    /// show which slot is taken instead of guessing from prose.
    /// </summary>
    private ActionResult BookingConflict(BookingConflictDetails blockingBooking)
    {
        return Problem(
            statusCode: StatusCodes.Status409Conflict,
            title: "Room already booked.",
            detail: string.Create(
                CultureInfo.InvariantCulture,
                $"The room is booked from {blockingBooking.StartAt:yyyy-MM-dd'T'HH:mm:ss'Z'} to "
                + $"{blockingBooking.EndAt:yyyy-MM-dd'T'HH:mm:ss'Z'}."),
            extensions: new Dictionary<string, object?>
            {
                [ErrorCodeExtensionName] = BookingConflictErrorCode,
                [BlockingBookingExtensionName] = blockingBooking,
            });
    }

    /// <summary>
    /// Answers a request that could not be decided because another writer held SQLite's write lock for
    /// longer than the connection waits. Retrying can succeed, so this is a temporary outage rather than an
    /// error in the request; <c>Retry-After</c> says so without the client having to read prose.
    /// </summary>
    private ActionResult DatabaseBusy()
    {
        Response.Headers.RetryAfter = DatabaseBusyRetryAfterSeconds;

        return Problem(
            statusCode: StatusCodes.Status503ServiceUnavailable,
            title: "Database busy.",
            detail: "The database stayed locked for longer than this request could wait; retry the request.",
            extensions: new Dictionary<string, object?>
            {
                [ErrorCodeExtensionName] = DatabaseBusyErrorCode,
            });
    }

    /// <summary>
    /// Recognises SQLite's busy failures, whether the statement that hit them was the transaction's own
    /// <c>BEGIN IMMEDIATE</c> (thrown as <see cref="SqliteException" />) or an insert EF Core wraps in a
    /// <see cref="DbUpdateException" />. <see cref="SqliteException.SqliteErrorCode" /> is the primary result
    /// code, so the extended codes (<c>SQLITE_BUSY_SNAPSHOT</c> and friends) are covered by the same values.
    /// </summary>
    private static bool IsDatabaseBusy(Exception exception)
    {
        var sqliteException = exception as SqliteException
            ?? (exception as DbUpdateException)?.InnerException as SqliteException;

        return sqliteException is not null
            && sqliteException.SqliteErrorCode is SqliteBusyResultCode or SqliteLockedResultCode;
    }

    /// <summary>
    /// Answers a cancellation for a booking that is already cancelled. The slot is not held by this row any
    /// more, so there is nothing left to release and a silent success would let the client believe it just
    /// freed time it had in fact freed earlier.
    /// </summary>
    private ActionResult AlreadyCancelled(int bookingId)
    {
        return Problem(
            statusCode: StatusCodes.Status409Conflict,
            title: "Booking already cancelled.",
            detail: string.Create(
                CultureInfo.InvariantCulture,
                $"Booking {bookingId} was already cancelled, so its slot was already free."),
            extensions: new Dictionary<string, object?>
            {
                [ErrorCodeExtensionName] = AlreadyCancelledErrorCode,
            });
    }

    /// <summary>
    /// Answers a cancellation for an identity the database does not hold. The request is well formed, so this
    /// is a missing resource rather than a field error.
    /// </summary>
    private ActionResult BookingNotFound(int bookingId)
    {
        return Problem(
            statusCode: StatusCodes.Status404NotFound,
            title: "Booking not found.",
            detail: string.Create(
                CultureInfo.InvariantCulture,
                $"No booking with identity {bookingId} exists."),
            extensions: new Dictionary<string, object?>
            {
                [ErrorCodeExtensionName] = BookingNotFoundErrorCode,
            });
    }

    /// <summary>
    /// Answers a request that named a room the database does not hold. The payload itself was valid, so this
    /// is a missing resource rather than a field error.
    /// </summary>
    private ActionResult RoomNotFound(int roomId)
    {
        return Problem(
            statusCode: StatusCodes.Status404NotFound,
            title: "Room not found.",
            detail: string.Create(
                CultureInfo.InvariantCulture,
                $"No room with identity {roomId} exists."),
            extensions: new Dictionary<string, object?>
            {
                [ErrorCodeExtensionName] = RoomNotFoundErrorCode,
            });
    }
}
