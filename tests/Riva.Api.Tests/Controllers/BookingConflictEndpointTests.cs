using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Riva.Api.Models;
using Xunit;

namespace Riva.Api.Tests.Controllers;

/// <summary>
/// Proves the overlap rule end to end: a real HTTP request against the fixture's migrated database, with the
/// rows read back through EF Core as the evidence for what was (and was not) stored. Intervals are half-open
/// <c>[startAt, endAt)</c>, so sharing a boundary is legal while every other kind of intersection is a 409
/// whose body names the booking that blocks the request. Concurrency is out of scope here (RIVA-8); these
/// requests are sequential. Seeded blockers are written through EF Core where a test needs a row the endpoint
/// itself would refuse to create (a cancelled booking, or two active bookings that already overlap).
/// </summary>
public sealed class BookingConflictEndpointTests : IClassFixture<RivaApiFixture>
{
    private static int _nextDayOffset;

    private readonly RivaApiFixture _database;
    private readonly HttpClient _client;

    public BookingConflictEndpointTests(RivaApiFixture database)
    {
        _database = database;
        _client = database.CreateClient();
    }

    /// <summary>
    /// Every kind of intersection with an existing 10:00-11:00 booking is refused, including the one that
    /// the schema's partial unique index would otherwise reject with a 500: a second interval that starts at
    /// the same instant.
    /// </summary>
    [Theory]
    [InlineData(630, 690)] // 10:30-11:30, overlaps the blocker's tail
    [InlineData(570, 630)] // 09:30-10:30, overlaps the blocker's head
    [InlineData(615, 645)] // 10:15-10:45, contained by the blocker
    [InlineData(540, 720)] // 09:00-12:00, contains the blocker
    [InlineData(600, 660)] // 10:00-11:00, identical
    [InlineData(600, 630)] // 10:00-10:30, same start instant
    public async Task Overlapping_booking_answers_409_and_persists_nothing(int startOffsetMinutes, int endOffsetMinutes)
    {
        var dayStart = NextDayStart();
        var blockerId = await CreateAndReadIdAsync(1, dayStart.AddHours(10), dayStart.AddHours(11));

        var response = await CreateAsync(
            1,
            dayStart.AddMinutes(startOffsetMinutes),
            dayStart.AddMinutes(endOffsetMinutes));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        using var problem = await ReadJsonAsync(response);
        Assert.Equal("booking_conflict", problem.RootElement.GetProperty("code").GetString());

        // The day holds exactly the row the accepted request persisted, unchanged: the refused interval left no
        // trace, and the booking it collided with was not rewritten on the way to the refusal.
        var stored = Assert.Single(await StoredBookingsAsync(dayStart));
        Assert.Equal(blockerId, stored.Id);
        Assert.Equal(1, stored.RoomId);
        Assert.Equal(dayStart.AddHours(10), stored.StartAt);
        Assert.Equal(dayStart.AddHours(11), stored.EndAt);
        Assert.Null(stored.CancelledAt);
    }

    [Fact]
    public async Task Conflict_body_names_the_blocking_bookings_identity_room_and_interval()
    {
        var dayStart = NextDayStart();
        var blockerStartAt = dayStart.AddHours(10);
        var blockerEndAt = dayStart.AddMinutes(645);
        var blockerId = await CreateAndReadIdAsync(1, blockerStartAt, blockerEndAt);

        var response = await CreateAsync(1, dayStart.AddMinutes(630), dayStart.AddMinutes(690));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        using var document = await ReadJsonAsync(response);
        var problem = document.RootElement;

        // RFC 7807 members, plus the snake_case code the client switches on and the blocking booking.
        Assert.Equal(409, problem.GetProperty("status").GetInt32());
        Assert.False(string.IsNullOrWhiteSpace(problem.GetProperty("type").GetString()));
        Assert.False(string.IsNullOrWhiteSpace(problem.GetProperty("title").GetString()));
        Assert.Equal("booking_conflict", problem.GetProperty("code").GetString());

        var booking = problem.GetProperty("booking");
        Assert.Equal(
            new[] { "endAt", "id", "roomId", "roomName", "startAt" },
            booking.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal));
        Assert.Equal(blockerId, booking.GetProperty("id").GetInt32());
        Assert.Equal(1, booking.GetProperty("roomId").GetInt32());
        Assert.Equal("Room A", booking.GetProperty("roomName").GetString());

        // The blocker's interval, not the interval of the request that was refused (10:30-11:30).
        Assert.Equal(Wire(blockerStartAt), booking.GetProperty("startAt").GetString());
        Assert.Equal(Wire(blockerEndAt), booking.GetProperty("endAt").GetString());
    }

    [Theory]
    [InlineData(true)] // the existing booking comes first, the new one starts exactly when it ends
    [InlineData(false)] // the existing booking comes second, the new one ends exactly when it starts
    public async Task Booking_sharing_a_boundary_with_an_active_booking_is_accepted(bool existingFirst)
    {
        var dayStart = NextDayStart();
        var firstStart = existingFirst ? dayStart.AddHours(10) : dayStart.AddHours(11);
        var secondStart = existingFirst ? dayStart.AddHours(11) : dayStart.AddHours(10);

        var existing = await CreateAsync(1, firstStart, firstStart.AddHours(1));
        Assert.Equal(HttpStatusCode.Created, existing.StatusCode);

        var response = await CreateAsync(1, secondStart, secondStart.AddHours(1));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        // Both intervals are on record exactly as they were sent, sharing the boundary rather than one of them
        // absorbing or shifting the other.
        var stored = await StoredBookingsAsync(dayStart);
        Assert.Equal(
            new[] { (firstStart, firstStart.AddHours(1)), (secondStart, secondStart.AddHours(1)) }
                .OrderBy(interval => interval.Item1),
            stored.Select(row => (row.StartAt, row.EndAt)).OrderBy(interval => interval.Item1));
    }

    [Fact]
    public async Task Same_instant_in_different_rooms_is_accepted_twice()
    {
        var dayStart = NextDayStart();
        var startAt = dayStart.AddHours(10);
        var endAt = dayStart.AddHours(11);

        var roomOne = await CreateAsync(1, startAt, endAt);
        var roomTwo = await CreateAsync(2, startAt, endAt);

        Assert.Equal(HttpStatusCode.Created, roomOne.StatusCode);
        Assert.Equal(HttpStatusCode.Created, roomTwo.StatusCode);

        // The rule is per room: one instant, two rows, one in each room, both stored as they were sent.
        var stored = await StoredBookingsAsync(dayStart);
        Assert.Equal(new[] { 1, 2 }, stored.Select(row => row.RoomId).Order());
        Assert.All(stored, row => Assert.Equal((startAt, endAt), (row.StartAt, row.EndAt)));
    }

    /// <summary>
    /// An unusable interval that also collides with a live booking is a 400 naming the field, not a 409 naming
    /// the blocker: the request is validated before the overlap check runs, so a request the product rules
    /// already reject never asks the database what the room holds.
    /// </summary>
    [Fact]
    public async Task Validation_wins_over_the_conflict_check()
    {
        var dayStart = NextDayStart();
        var blockerId = await CreateAndReadIdAsync(1, dayStart.AddHours(10), dayStart.AddHours(11));

        // The interval sits inside the blocker and ends where it starts, so it is both a conflict and invalid.
        var response = await CreateAsync(1, dayStart.AddMinutes(630), dayStart.AddMinutes(630));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        using var problem = await ReadJsonAsync(response);
        Assert.Equal("validation_failed", problem.RootElement.GetProperty("code").GetString());
        Assert.Equal(
            new[] { "endAt" },
            problem.RootElement.GetProperty("errors").EnumerateObject().Select(property => property.Name));

        var stored = Assert.Single(await StoredBookingsAsync(dayStart));
        Assert.Equal(blockerId, stored.Id);
        Assert.Null(stored.CancelledAt);
    }

    /// <summary>
    /// A cancelled booking holds no time, so a request that overlaps only it is accepted — whether it sits
    /// inside the cancelled interval or spans the whole of it. RIVA-9 adds the endpoint that cancels a
    /// booking, so the row is written directly with its <c>CancelledAt</c> stamped.
    /// </summary>
    [Theory]
    [InlineData(630, 660)] // 10:30-11:00, inside the cancelled interval
    [InlineData(540, 720)] // 09:00-12:00, spans the cancelled interval
    public async Task Overlap_with_a_cancelled_booking_only_is_accepted(int startOffsetMinutes, int endOffsetMinutes)
    {
        var dayStart = NextDayStart();
        await SeedAsync(
            roomId: 1,
            startAt: dayStart.AddHours(10),
            endAt: dayStart.AddHours(11),
            cancelledAt: dayStart);

        var response = await CreateAsync(
            1,
            dayStart.AddMinutes(startOffsetMinutes),
            dayStart.AddMinutes(endOffsetMinutes));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal(2, await CountStoredAsync(dayStart));
    }

    /// <summary>
    /// The boundary is judged to the tick, which is the sharpest available proof that the comparison is
    /// half-open rather than "same minute" or inclusive of the end: one tick past the blocker's end is a
    /// conflict, exactly at it is not.
    /// </summary>
    [Theory]
    [InlineData(0, HttpStatusCode.Created)] // ends exactly when the blocker starts
    [InlineData(1, HttpStatusCode.Conflict)] // ends one tick after the blocker starts
    public async Task Boundary_is_judged_to_the_tick(int endOffsetTicks, HttpStatusCode expected)
    {
        var dayStart = NextDayStart();
        var blockerStartAt = dayStart.AddHours(10);
        var existing = await CreateAsync(1, blockerStartAt, blockerStartAt.AddHours(1));
        Assert.Equal(HttpStatusCode.Created, existing.StatusCode);

        var startAt = blockerStartAt.AddMinutes(-30);
        var response = await CreateAsync(1, startAt, blockerStartAt.AddTicks(endOffsetTicks));

        Assert.Equal(expected, response.StatusCode);
        Assert.Equal(expected == HttpStatusCode.Created ? 2 : 1, await CountStoredAsync(dayStart));
    }

    /// <summary>
    /// One request against several blockers names the earliest of them: with rows written around the endpoint
    /// the choice has to be deterministic, or the same request would report a different booking each time.
    /// </summary>
    [Fact]
    public async Task Earliest_blocking_booking_is_the_one_reported()
    {
        var dayStart = NextDayStart();
        var earliestBlockerId = await SeedAsync(roomId: 1, startAt: dayStart.AddHours(10), endAt: dayStart.AddHours(11));
        await SeedAsync(roomId: 1, startAt: dayStart.AddMinutes(630), endAt: dayStart.AddHours(12));

        var response = await CreateAsync(1, dayStart.AddMinutes(645), dayStart.AddMinutes(675));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);

        using var problem = await ReadJsonAsync(response);
        var blockingBooking = problem.RootElement.GetProperty("booking");

        Assert.Equal(earliestBlockerId, blockingBooking.GetProperty("id").GetInt32());
        Assert.Equal(Wire(dayStart.AddHours(10)), blockingBooking.GetProperty("startAt").GetString());
    }

    /// <summary>
    /// A day no other test uses: the class shares one database, so an assertion about "the bookings of this
    /// day" has to own its day to stay true regardless of test order.
    /// </summary>
    private static DateTime NextDayStart()
    {
        var day = new DateOnly(2040, 1, 1).AddDays(10 * Interlocked.Increment(ref _nextDayOffset));

        return day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
    }

    /// <summary>The wire form the API itself emits: whole seconds, UTC, <c>Z</c>-suffixed.</summary>
    private static string Wire(DateTime instant)
    {
        return instant.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
    }

    /// <summary>The same instant written with seven fractional digits, so a tick is representable on the wire.</summary>
    private static string WirePrecise(DateTime instant)
    {
        return instant.ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'", CultureInfo.InvariantCulture);
    }

    private Task<HttpResponseMessage> CreateAsync(int roomId, DateTime startAt, DateTime endAt)
    {
        return _client.PostAsJsonAsync("/api/bookings", new
        {
            bookerName = "Ada Lovelace",
            roomId,
            startAt = WirePrecise(startAt),
            endAt = WirePrecise(endAt),
        });
    }

    private async Task<int> CreateAndReadIdAsync(int roomId, DateTime startAt, DateTime endAt)
    {
        var response = await CreateAsync(roomId, startAt, endAt);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        using var document = await ReadJsonAsync(response);

        return document.RootElement.GetProperty("id").GetInt32();
    }

    private static async Task<JsonDocument> ReadJsonAsync(HttpResponseMessage response)
    {
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync());
    }

    private async Task<int> CountStoredAsync(DateTime dayStart)
    {
        var dayEnd = dayStart.AddDays(1);

        await using var context = _database.CreateDbContext();

        return await context.Bookings.CountAsync(booking =>
            booking.StartAt >= dayStart && booking.StartAt < dayEnd);
    }

    /// <summary>
    /// The rows that start inside one day, read back through EF Core: an assertion about "what was persisted"
    /// has to describe the database, not repeat what a response body claimed.
    /// </summary>
    private async Task<IReadOnlyList<StoredBooking>> StoredBookingsAsync(DateTime dayStart)
    {
        var dayEnd = dayStart.AddDays(1);

        await using var context = _database.CreateDbContext();

        return await context
            .Bookings
            .AsNoTracking()
            .Where(booking => booking.StartAt >= dayStart && booking.StartAt < dayEnd)
            .OrderBy(booking => booking.Id)
            .Select(booking => new StoredBooking(
                booking.Id,
                booking.RoomId,
                booking.StartAt,
                booking.EndAt,
                booking.CancelledAt))
            .ToListAsync();
    }

    /// <summary>
    /// Writes one row straight through EF Core, for state the endpoint itself refuses to produce: a cancelled
    /// booking (RIVA-9 owns cancellation) or a second active booking that already overlaps the first.
    /// </summary>
    private async Task<int> SeedAsync(int roomId, DateTime startAt, DateTime endAt, DateTime? cancelledAt = null)
    {
        await using var context = _database.CreateDbContext();
        var booking = new Booking
        {
            RoomId = roomId,
            BookerName = "Grace Hopper",
            StartAt = startAt,
            EndAt = endAt,
            CancelledAt = cancelledAt,
        };

        context.Bookings.Add(booking);
        await context.SaveChangesAsync();

        return booking.Id;
    }

    /// <summary>One booking row as the database holds it, for assertions about persisted intervals.</summary>
    private sealed record StoredBooking(
        int Id,
        int RoomId,
        DateTime StartAt,
        DateTime EndAt,
        DateTime? CancelledAt);
}
