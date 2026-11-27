using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Riva.Api.Contracts;
using Riva.Api.Data;
using Riva.Api.Models;
using Riva.Api.Validation;

namespace Riva.Api.Controllers;

/// <summary>
/// Reads the bookings of one UTC day and creates new ones. The day window is a backend concern: the client
/// asks for a calendar date and gets one flat array for it, which it groups by room. Only active bookings
/// are listed, and the order is deterministic (room, then start) so the schedule never reshuffles between
/// requests. Creation validates the whole request before touching the database and answers one RFC 7807
/// body holding every violation, so the client never has to string-match prose and never sees a constraint
/// failure from SQLite as a 500. A request for time the room already holds is a 409 whose body names the
/// booking that blocks it; overlap is judged over half-open intervals, so adjacent bookings are legal.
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

    /// <summary>The <see cref="ProblemDetails" /> extension member carrying the blocking booking.</summary>
    private const string BlockingBookingExtensionName = "booking";

    [HttpGet]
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

        var dayStart = day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);

        // The last representable day has no next midnight; it needs no upper bound because no stored
        // start can be later than it.
        var dayEnd = day == DateOnly.MaxValue ? DateTime.MaxValue : dayStart.AddDays(1);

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

    [HttpPost]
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

        // The overlap check runs before the entity is built and added, so a rejected request never reaches
        // the INSERT. That also keeps the schema's partial unique index from turning an equal start instant
        // in the same room into a 500: two intervals that begin together overlap under this predicate.
        var blockingBooking = await FindBlockingBookingAsync(validatedBooking, cancellationToken);

        if (blockingBooking is not null)
        {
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

        var response = new BookingResponse(
            booking.Id,
            booking.RoomId,
            roomName,
            booking.BookerName,
            booking.StartAt,
            booking.EndAt);

        // The created booking is addressable by its identity; RIVA-9 hangs cancellation off the same URI.
        var location = string.Create(CultureInfo.InvariantCulture, $"/api/bookings/{booking.Id}");

        return Created(location, response);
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
