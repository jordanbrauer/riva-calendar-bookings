using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Riva.Api.Contracts;
using Riva.Api.Data;

namespace Riva.Api.Controllers;

/// <summary>
/// Reads the bookings of one UTC day. The day window is a backend concern: the client asks for a calendar
/// date and gets one flat array for it, which it groups by room. Only active bookings are listed, and the
/// order is deterministic (room, then start) so the schedule never reshuffles between requests.
/// </summary>
[ApiController]
[Route("api/bookings")]
public sealed class BookingsController(BookingDbContext context) : ControllerBase
{
    private const string DateParameterName = "date";
    private const string DateParameterFormat = "yyyy-MM-dd";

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
}
