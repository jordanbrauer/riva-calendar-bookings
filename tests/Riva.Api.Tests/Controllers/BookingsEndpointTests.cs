using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Riva.Api.Models;
using Xunit;

namespace Riva.Api.Tests.Controllers;

/// <summary>
/// Proves the day listing end to end: a real HTTP request against the fixture's migrated database, with the
/// rows a test persists through EF Core as the only evidence. Every test asks for its own day, so the
/// database the class shares cannot leak one test's bookings into another's expectations.
/// </summary>
public sealed class BookingsEndpointTests : IClassFixture<RivaApiFixture>
{
    /// <summary>
    /// ISO-8601 UTC with the <c>Z</c> suffix and, at most, the seven fractional digits a .NET
    /// <see cref="DateTime"/> can carry.
    /// </summary>
    private static readonly Regex UtcInstantPattern = new(
        @"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}(?:\.\d{1,7})?Z$",
        RegexOptions.CultureInvariant);

    private static int _dayOffset;

    private readonly RivaApiFixture _database;
    private readonly HttpClient _client;

    public BookingsEndpointTests(RivaApiFixture database)
    {
        _database = database;
        _client = database.CreateClient();
    }

    [Fact]
    public async Task Day_listing_holds_the_active_bookings_that_start_inside_the_utc_day()
    {
        var dayStart = NextDayStart();
        var dayEnd = dayStart.AddDays(1);

        // Included: the first and last instants of the day, and a booking that starts in the day but runs
        // into the next one (a booking belongs to the day it starts in).
        var midnight = await AddBookingAsync(1, dayStart, dayStart.AddHours(1));
        var lastInstant = await AddBookingAsync(2, dayEnd.AddTicks(-1), dayEnd);
        var runsIntoTomorrow = await AddBookingAsync(3, dayStart.AddHours(23), dayEnd.AddHours(1));

        // Excluded: a start before the day, a start on the next day, and a cancelled booking.
        await AddBookingAsync(1, dayStart.AddTicks(-1), dayStart.AddHours(2));
        await AddBookingAsync(2, dayEnd, dayEnd.AddHours(1));
        await AddBookingAsync(3, dayStart.AddHours(12), dayStart.AddHours(13), cancelledAt: dayStart);

        var bookings = await GetDayAsync(dayStart);

        Assert.Equal(
            new[] { midnight, lastInstant, runsIntoTomorrow },
            bookings.Select(booking => booking.Id).Order());
    }

    [Fact]
    public async Task Cancelled_bookings_are_not_listed()
    {
        var dayStart = NextDayStart();

        var active = await AddBookingAsync(1, dayStart.AddHours(9), dayStart.AddHours(10));
        var cancelled = await AddBookingAsync(
            1,
            dayStart.AddHours(10),
            dayStart.AddHours(11),
            cancelledAt: dayStart.AddHours(10));

        var bookings = await GetDayAsync(dayStart);

        Assert.Equal(new[] { active }, bookings.Select(booking => booking.Id));
        Assert.DoesNotContain(cancelled, bookings.Select(booking => booking.Id));
    }

    [Fact]
    public async Task Day_listing_carries_each_bookings_room_identity_and_room_name()
    {
        var dayStart = NextDayStart();
        var startAt = dayStart.AddHours(10);
        var endAt = startAt.AddMinutes(45);
        await AddBookingAsync(2, startAt, endAt, "Grace Hopper");

        var booking = Assert.Single(await GetDayAsync(dayStart));

        Assert.Equal(2, booking.RoomId);
        Assert.Equal("Room B", booking.RoomName);
        Assert.Equal("Grace Hopper", booking.BookerName);
    }

    [Fact]
    public async Task Booking_instants_are_iso_8601_utc_with_a_z_suffix()
    {
        var dayStart = NextDayStart();

        // A whole second and a sub-second instant, because the serialiser trims or keeps the fraction
        // depending on the value, while the Z suffix must be there either way.
        await AddBookingAsync(1, dayStart.AddHours(10), dayStart.AddHours(11));
        await AddBookingAsync(2, dayStart.AddHours(11).AddTicks(5_000_000), dayStart.AddHours(12));

        var bookings = await GetDayAsync(dayStart);
        var wholeSecond = Assert.Single(bookings, booking => booking.RoomId == 1);
        var fractional = Assert.Single(bookings, booking => booking.RoomId == 2);

        Assert.Equal($"{dayStart.AddHours(10):yyyy-MM-dd'T'HH:mm:ss}Z", wholeSecond.StartAt);
        Assert.Equal(".5", fractional.StartAt[19..21]);
        Assert.Matches(UtcInstantPattern, fractional.StartAt);

        foreach (var booking in bookings)
        {
            Assert.Matches(UtcInstantPattern, booking.StartAt);
            Assert.Matches(UtcInstantPattern, booking.EndAt);
        }
    }

    [Fact]
    public async Task Missing_date_returns_400_with_a_field_level_error_and_no_bookings()
    {
        var dayStart = NextDayStart();
        await AddBookingAsync(1, dayStart.AddHours(10), dayStart.AddHours(11), "Zoe Quux");

        var response = await _client.GetAsync("/api/bookings");

        await AssertDateRejectedAsync(response, bookingBookerNameThatMustNotLeak: "Zoe Quux");
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-a-date")]
    [InlineData("2026-13-01")]
    [InlineData("2026-02-30")]
    [InlineData("03/02/2026")]
    [InlineData("2026-3-2")]
    [InlineData("2026-03-02T00:00:00Z")]
    public async Task Unparseable_date_returns_400_with_a_field_level_error(string date)
    {
        var response = await _client.GetAsync($"/api/bookings?date={Uri.EscapeDataString(date)}");

        await AssertDateRejectedAsync(response);
    }

    [Fact]
    public async Task The_first_representable_date_is_listed_rather_than_failing()
    {
        // Both ends of DateOnly are parseable, so neither may fail; nothing starts on the earliest day here.
        var response = await _client.GetAsync("/api/bookings?date=0001-01-01");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("[]", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task The_last_representable_date_lists_the_booking_stored_on_it()
    {
        // The last day has no next midnight, so the action clamps the window instead of adding a day. A row on
        // that day is what proves the clamped window still covers it: without the clamp the request throws, and a
        // clamp that stopped short of the row would answer an empty list. The row sits at the start of the day
        // because the bound itself is held as DateTime.MaxValue, whose conversion depends on the host zone (see
        // the recorded defect on RIVA-15); a row later in the day would make this test host-dependent.
        var dayStart = new DateOnly(9999, 12, 31).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var id = await AddBookingAsync(1, dayStart, dayStart.AddHours(1));

        var booking = Assert.Single(await GetDayAsync(dayStart));

        Assert.Equal(id, booking.Id);
        Assert.Equal(1, booking.RoomId);
        Assert.Equal("Room A", booking.RoomName);
        Assert.Equal("9999-12-31T00:00:00Z", booking.StartAt);
        Assert.Equal("9999-12-31T01:00:00Z", booking.EndAt);
    }

    [Fact]
    public async Task Day_listing_is_ordered_by_room_then_start()
    {
        var dayStart = NextDayStart();

        var roomOneLate = await AddBookingAsync(1, dayStart.AddHours(14), dayStart.AddHours(15));
        var roomThreeEarly = await AddBookingAsync(3, dayStart.AddHours(9), dayStart.AddHours(10));
        var roomTwoMidday = await AddBookingAsync(2, dayStart.AddHours(12), dayStart.AddHours(13));
        var roomOneEarly = await AddBookingAsync(1, dayStart.AddHours(8), dayStart.AddHours(9));

        var bookings = await GetDayAsync(dayStart);

        Assert.Equal(
            new[] { roomOneEarly, roomOneLate, roomTwoMidday, roomThreeEarly },
            bookings.Select(booking => booking.Id));
    }

    [Fact]
    public async Task Day_without_bookings_returns_an_empty_array()
    {
        var dayStart = NextDayStart();

        var response = await _client.GetAsync($"/api/bookings?date={dayStart:yyyy-MM-dd}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("[]", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Day_listing_returns_json_without_navigation_cycles()
    {
        var dayStart = NextDayStart();
        await AddBookingAsync(1, dayStart.AddHours(10), dayStart.AddHours(11));

        var response = await _client.GetAsync($"/api/bookings?date={dayStart:yyyy-MM-dd}");

        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var booking = document.RootElement[0];

        // Exactly the contract fields: a serialised Booking entity would carry a "room" navigation here.
        Assert.Equal(
            new[] { "bookerName", "endAt", "id", "roomId", "roomName", "startAt" },
            booking.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal));
        Assert.False(booking.TryGetProperty("room", out _));
    }

    /// <summary>
    /// A day no other test uses: the class shares one database, so an assertion about "the day listing"
    /// has to own its day to stay true regardless of test order. The days are spaced apart because a test
    /// that proves exclusion also writes rows on the neighbouring days.
    /// </summary>
    private static DateTime NextDayStart()
    {
        var day = new DateOnly(2030, 1, 1).AddDays(10 * Interlocked.Increment(ref _dayOffset));

        return day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
    }

    private async Task<int> AddBookingAsync(
        int roomId,
        DateTime startAt,
        DateTime endAt,
        string bookerName = "Ada Lovelace",
        DateTime? cancelledAt = null)
    {
        await using var context = _database.CreateDbContext();
        var booking = new Booking
        {
            RoomId = roomId,
            BookerName = bookerName,
            StartAt = startAt,
            EndAt = endAt,
            CancelledAt = cancelledAt,
        };

        context.Bookings.Add(booking);
        await context.SaveChangesAsync();

        return booking.Id;
    }

    private async Task<IReadOnlyList<BookingPayload>> GetDayAsync(DateTime dayStart)
    {
        var response = await _client.GetAsync($"/api/bookings?date={dayStart:yyyy-MM-dd}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        return document
            .RootElement
            .EnumerateArray()
            .Select(booking => new BookingPayload(
                booking.GetProperty("id").GetInt32(),
                booking.GetProperty("roomId").GetInt32(),
                booking.GetProperty("roomName").GetString()!,
                booking.GetProperty("bookerName").GetString()!,
                booking.GetProperty("startAt").GetString()!,
                booking.GetProperty("endAt").GetString()!))
            .ToArray();
    }

    private static async Task AssertDateRejectedAsync(
        HttpResponseMessage response,
        string? bookingBookerNameThatMustNotLeak = null)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        var body = await response.Content.ReadAsStringAsync();
        using var problem = JsonDocument.Parse(body);

        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(400, problem.RootElement.GetProperty("status").GetInt32());

        var errors = problem.RootElement.GetProperty("errors");
        Assert.True(errors.TryGetProperty("date", out var dateErrors), "the error must be keyed to the date parameter");
        Assert.NotEmpty(dateErrors.EnumerateArray());

        if (bookingBookerNameThatMustNotLeak is not null)
        {
            // The failure returned no booking data at all, so it cannot have fallen through to an
            // unfiltered listing.
            Assert.DoesNotContain(bookingBookerNameThatMustNotLeak, body, StringComparison.Ordinal);
        }
    }

    private sealed record BookingPayload(
        int Id,
        int RoomId,
        string RoomName,
        string BookerName,
        string StartAt,
        string EndAt);
}
