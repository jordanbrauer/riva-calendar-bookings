using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Riva.Api.Data;
using Xunit;

namespace Riva.Api.Tests.Controllers;

/// <summary>
/// Proves cancellation end to end: a real HTTP request against the fixture's migrated database, with the rows
/// read back through EF Core as the evidence for what was (and was not) stored. Cancelling is a soft cancel —
/// the row keeps the interval, room and booker it was created with and gains a cancellation timestamp — so the
/// slot is released without losing what was booked. The failure paths are part of the contract: an unknown
/// identity is a 404 and a second cancellation is a 409, and neither changes a row. Each test owns its own day,
/// because the class shares one database. The last two tests cover the cases a single sequential request
/// cannot: two cancellations sent together, and a write lock held by another connection.
/// </summary>
public sealed class CancelBookingEndpointTests : IClassFixture<RivaApiFixture>
{
    /// <summary>How many times a racing pair of cancellations is repeated.</summary>
    private const int PairAttempts = 8;

    private static readonly TimeSpan BlockingHold = TimeSpan.FromMilliseconds(400);

    /// <summary>The default is thirty seconds; one is enough to prove the mapping without stalling the suite.</summary>
    private static readonly TimeSpan ShortCommandTimeout = TimeSpan.FromSeconds(1);

    private static int _nextDayOffset;

    private readonly RivaApiFixture _database;
    private readonly HttpClient _client;

    public CancelBookingEndpointTests(RivaApiFixture database)
    {
        _database = database;
        _client = database.CreateClient();
    }

    /// <summary>
    /// The happy path: 204 with no body, and the row is still there. Counting every row of the day — cancelled
    /// or not — is what distinguishes a soft cancel from a delete.
    /// </summary>
    [Fact]
    public async Task Cancelling_an_active_booking_answers_204_and_keeps_the_cancelled_row()
    {
        var dayStart = NextDayStart();
        var bookingId = await CreateAsync(1, dayStart.AddHours(10), dayStart.AddHours(11));
        var before = DateTime.UtcNow;

        var response = await _client.DeleteAsync($"/api/bookings/{bookingId}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsByteArrayAsync());

        var stored = Assert.Single(await StoredBookingsAsync(dayStart));

        Assert.Equal(bookingId, stored.Id);
        Assert.NotNull(stored.CancelledAt);
        Assert.Equal(DateTimeKind.Utc, stored.CancelledAt!.Value.Kind);
        Assert.InRange(stored.CancelledAt.Value, before.AddSeconds(-1), DateTime.UtcNow.AddSeconds(1));
    }

    /// <summary>
    /// A cancelled booking holds no time for the listing: the row stays in the database but the day it was
    /// booked on no longer shows it.
    /// </summary>
    [Fact]
    public async Task Cancelled_booking_disappears_from_the_day_listing()
    {
        var dayStart = NextDayStart();
        var cancelledId = await CreateAsync(1, dayStart.AddHours(10), dayStart.AddHours(11));
        var keptId = await CreateAsync(2, dayStart.AddHours(10), dayStart.AddHours(11));

        Assert.Equal(new[] { cancelledId, keptId }, await ListedIdsAsync(dayStart));

        var response = await _client.DeleteAsync($"/api/bookings/{cancelledId}");
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        Assert.Equal(new[] { keptId }, await ListedIdsAsync(dayStart));

        // The row itself is still stored, just cancelled: the listing filtered it, nothing deleted it.
        Assert.Equal(2, (await StoredBookingsAsync(dayStart)).Count);
    }

    /// <summary>
    /// The release is the point of cancellation: the same room accepts the interval that was refused before,
    /// and only the new booking is active afterwards.
    /// </summary>
    [Fact]
    public async Task Cancelled_booking_stops_blocking_the_room()
    {
        var dayStart = NextDayStart();
        var bookingId = await CreateAsync(1, dayStart.AddHours(10), dayStart.AddHours(11));

        var refused = await PostAsync(1, dayStart.AddMinutes(630), dayStart.AddMinutes(690));
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);

        var response = await _client.DeleteAsync($"/api/bookings/{bookingId}");
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        var accepted = await PostAsync(1, dayStart.AddMinutes(630), dayStart.AddMinutes(690));
        Assert.Equal(HttpStatusCode.Created, accepted.StatusCode);

        var rows = await StoredBookingsAsync(dayStart);

        Assert.Equal(2, rows.Count);
        Assert.Single(rows, row => row.Id == bookingId && row.CancelledAt is not null);
        Assert.Single(rows, row => row.CancelledAt is null);
    }

    /// <summary>
    /// An identity the database does not hold is a 404 with the same RFC 7807 envelope every other error uses,
    /// and the whole table is identical afterwards — a refusal cannot smuggle in a write.
    /// </summary>
    [Fact]
    public async Task Cancelling_an_unknown_identity_answers_404_and_changes_no_row()
    {
        var dayStart = NextDayStart();
        await CreateAsync(1, dayStart.AddHours(10), dayStart.AddHours(11));
        var before = await AllBookingsAsync();

        var response = await _client.DeleteAsync("/api/bookings/999999");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        using var document = await ReadJsonAsync(response);
        var problem = document.RootElement;

        Assert.Equal(404, problem.GetProperty("status").GetInt32());
        Assert.False(string.IsNullOrWhiteSpace(problem.GetProperty("type").GetString()));
        Assert.False(string.IsNullOrWhiteSpace(problem.GetProperty("title").GetString()));
        Assert.Equal("booking_not_found", problem.GetProperty("code").GetString());

        Assert.Equal(before, await AllBookingsAsync());
    }

    /// <summary>
    /// The route constrains the identity to an integer, so a non-numeric one never reaches the action. It is
    /// still a 404 rather than a 400 or a 500, and still changes nothing.
    /// </summary>
    [Fact]
    public async Task Cancelling_a_non_numeric_identity_is_still_404()
    {
        var before = await AllBookingsAsync();

        var response = await _client.DeleteAsync("/api/bookings/not-a-booking");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(before, await AllBookingsAsync());
    }

    /// <summary>
    /// A second cancellation is refused with the settled code, and the row — including the timestamp the first
    /// cancellation stored — is exactly what it was. Reporting 204 again would tell the client it had just
    /// released a slot it released earlier.
    /// </summary>
    [Fact]
    public async Task Cancelling_an_already_cancelled_booking_answers_409_and_changes_no_row()
    {
        var dayStart = NextDayStart();
        var bookingId = await CreateAsync(1, dayStart.AddHours(10), dayStart.AddHours(11));

        var cancelled = await _client.DeleteAsync($"/api/bookings/{bookingId}");
        Assert.Equal(HttpStatusCode.NoContent, cancelled.StatusCode);

        var before = await AllBookingsAsync();

        var response = await _client.DeleteAsync($"/api/bookings/{bookingId}");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        using var document = await ReadJsonAsync(response);
        var problem = document.RootElement;

        Assert.Equal(409, problem.GetProperty("status").GetInt32());
        Assert.False(string.IsNullOrWhiteSpace(problem.GetProperty("title").GetString()));
        Assert.Equal("already_cancelled", problem.GetProperty("code").GetString());

        Assert.Equal(before, await AllBookingsAsync());
    }

    /// <summary>
    /// The slot is bookable again after a cancellation and the new booking is a new active row beside the
    /// cancelled one. The same-start-instant case is deliberate: cancelling takes the row out of the schema's
    /// partial unique index <c>(RoomId, StartAt) WHERE "CancelledAt" IS NULL</c>, so a new active booking may
    /// reuse that instant. RIVA-2 recorded that re-activating a cancelled duplicate would raise SQLite UNIQUE
    /// 2067; cancellation is terminal and never clears the timestamp, so that path does not exist here.
    /// </summary>
    [Theory]
    [InlineData(600, 660)] // 10:00-11:00, the cancelled interval itself
    [InlineData(615, 645)] // 10:15-10:45, contained by the cancelled interval
    [InlineData(600, 630)] // 10:00-10:30, the same start instant as the cancelled row
    public async Task Cancelled_slot_is_bookable_again_and_persists_a_new_active_row(
        int startOffsetMinutes,
        int endOffsetMinutes)
    {
        var dayStart = NextDayStart();
        var cancelledId = await CreateAsync(1, dayStart.AddHours(10), dayStart.AddHours(11));

        var response = await _client.DeleteAsync($"/api/bookings/{cancelledId}");
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        var newId = await CreateAsync(
            1,
            dayStart.AddMinutes(startOffsetMinutes),
            dayStart.AddMinutes(endOffsetMinutes));

        Assert.NotEqual(cancelledId, newId);

        var rows = await StoredBookingsAsync(dayStart);

        // Two rows, not one: the cancelled booking was kept and the new one was inserted beside it.
        Assert.Equal(2, rows.Count);
        Assert.Single(rows, row => row.Id == cancelledId && row.CancelledAt is not null);

        var active = Assert.Single(rows, row => row.CancelledAt is null);
        Assert.Equal(newId, active.Id);
        Assert.Equal(dayStart.AddMinutes(startOffsetMinutes), active.StartAt);
        Assert.Equal(dayStart.AddMinutes(endOffsetMinutes), active.EndAt);
    }

    /// <summary>
    /// Everything the booking was made of survives the cancellation: the interval to the tick, the room and the
    /// booker name. Only <c>CancelledAt</c> changes, and the creation timestamp does not move either.
    /// </summary>
    [Fact]
    public async Task Cancellation_does_not_alter_the_start_end_room_or_booker_name()
    {
        var dayStart = NextDayStart();
        var startAt = dayStart.AddMinutes(615).AddTicks(1234567);
        var endAt = dayStart.AddMinutes(645).AddTicks(7654321);
        var bookingId = await CreateAsync(2, startAt, endAt, bookerName: "Grace Hopper");

        var before = Assert.Single(await StoredBookingsAsync(dayStart));
        Assert.Null(before.CancelledAt);

        var response = await _client.DeleteAsync($"/api/bookings/{bookingId}");
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        var after = Assert.Single(await StoredBookingsAsync(dayStart));

        Assert.Equal(bookingId, after.Id);
        Assert.Equal(before.StartAt, after.StartAt);
        Assert.Equal(before.EndAt, after.EndAt);
        Assert.Equal(2, after.RoomId);
        Assert.Equal("Grace Hopper", after.BookerName);
        Assert.Equal(before.CreatedAt, after.CreatedAt);
        Assert.NotNull(after.CancelledAt);
    }

    /// <summary>
    /// Two cancellations of one booking arriving together: exactly one releases the slot and the other is told
    /// it is already cancelled. The conditional UPDATE is what makes this hold — the loser matches no row
    /// instead of overwriting the winner's timestamp — and the repetition gives the scheduler a chance to order
    /// them either way.
    /// </summary>
    [Fact]
    public async Task Two_cancellations_sent_together_cancel_the_booking_once()
    {
        for (var attempt = 0; attempt < PairAttempts; attempt++)
        {
            var dayStart = NextDayStart();
            var bookingId = await CreateAsync(1, dayStart.AddHours(10), dayStart.AddHours(11));

            using var gate = new Barrier(2);
            var sends = Enumerable
                .Range(0, 2)
                .Select(_ => Task.Run(async () =>
                {
                    gate.SignalAndWait();

                    return await _client.DeleteAsync($"/api/bookings/{bookingId}");
                }))
                .ToArray();

            var responses = await Task.WhenAll(sends);

            Assert.Equal(
                new[] { 204, 409 },
                responses.Select(response => (int)response.StatusCode).OrderBy(status => status));

            var refused = responses.Single(response => response.StatusCode == HttpStatusCode.Conflict);
            Assert.Equal("application/problem+json", refused.Content.Headers.ContentType?.MediaType);

            using var problem = await ReadJsonAsync(refused);
            Assert.Equal("already_cancelled", problem.RootElement.GetProperty("code").GetString());

            var stored = Assert.Single(await StoredBookingsAsync(dayStart));
            Assert.NotNull(stored.CancelledAt);
        }
    }

    /// <summary>
    /// A cancellation that finds SQLite's write lock held by another connection must not become a 500. The wait
    /// is bounded by the connection's timeouts, which are lowered here, and the answer is the same retryable 503
    /// creation uses. The booking stays active because nothing was stamped.
    /// </summary>
    [Fact]
    public async Task A_cancellation_whose_write_wait_expires_answers_503_and_changes_nothing()
    {
        var dayStart = NextDayStart();
        var bookingId = await CreateAsync(1, dayStart.AddHours(10), dayStart.AddHours(11));

        // Only the timeouts change: the data source is still this fixture's database. Pooling is off so this
        // host leaves no pooled handle behind for the fixture's file deletion.
        var impatient = new SqliteConnectionStringBuilder(_database.ConnectionString)
        {
            DefaultTimeout = (int)ShortCommandTimeout.TotalSeconds,
            Pooling = false,
        }.ConnectionString;

        using var application = _database.CreateApplication(new Dictionary<string, string?>
        {
            [$"ConnectionStrings:{DatabaseConfiguration.ConnectionStringName}"] = impatient,
            [DatabaseConfiguration.BusyTimeoutMillisecondsKey] = "150",
        });
        using var client = application.CreateClient();

        await using var lockConnection = new SqliteConnection(_database.ConnectionString);
        await lockConnection.OpenAsync();
        await ExecuteAsync(lockConnection, "BEGIN IMMEDIATE;");

        var response = await client.DeleteAsync($"/api/bookings/{bookingId}");

        await ExecuteAsync(lockConnection, "COMMIT;");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(TimeSpan.FromSeconds(1), response.Headers.RetryAfter?.Delta);

        using var problem = await ReadJsonAsync(response);
        Assert.Equal(503, problem.RootElement.GetProperty("status").GetInt32());
        Assert.Equal("database_busy", problem.RootElement.GetProperty("code").GetString());

        var stored = Assert.Single(await StoredBookingsAsync(dayStart));
        Assert.Null(stored.CancelledAt);
    }

    /// <summary>
    /// A day no other test uses: the class shares one database, so an assertion about "the bookings of this
    /// day" has to own its day to stay true regardless of test order.
    /// </summary>
    private static DateTime NextDayStart()
    {
        var day = new DateOnly(2060, 1, 1).AddDays(10 * Interlocked.Increment(ref _nextDayOffset));

        return day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
    }

    /// <summary>The same instant written with seven fractional digits, so a tick is representable on the wire.</summary>
    private static string Wire(DateTime instant)
    {
        return instant.ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'", CultureInfo.InvariantCulture);
    }

    private static async Task<JsonDocument> ReadJsonAsync(HttpResponseMessage response)
    {
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync());
    }

    private static async Task ExecuteAsync(SqliteConnection connection, string statement)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = statement;
        await command.ExecuteNonQueryAsync();
    }

    private Task<HttpResponseMessage> PostAsync(int roomId, DateTime startAt, DateTime endAt)
    {
        return _client.PostAsJsonAsync("/api/bookings", new
        {
            bookerName = "Ada Lovelace",
            roomId,
            startAt = Wire(startAt),
            endAt = Wire(endAt),
        });
    }

    private async Task<int> CreateAsync(
        int roomId,
        DateTime startAt,
        DateTime endAt,
        string bookerName = "Ada Lovelace")
    {
        var response = await _client.PostAsJsonAsync("/api/bookings", new
        {
            bookerName,
            roomId,
            startAt = Wire(startAt),
            endAt = Wire(endAt),
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        using var document = await ReadJsonAsync(response);

        return document.RootElement.GetProperty("id").GetInt32();
    }

    private async Task<IReadOnlyList<int>> ListedIdsAsync(DateTime dayStart)
    {
        var date = dayStart.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        using var document = await ReadJsonAsync(await _client.GetAsync($"/api/bookings?date={date}"));

        return document
            .RootElement
            .EnumerateArray()
            .Select(booking => booking.GetProperty("id").GetInt32())
            .Order()
            .ToArray();
    }

    /// <summary>Every row that starts inside one day, cancelled or not, ordered by identity.</summary>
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
                booking.BookerName,
                booking.StartAt,
                booking.EndAt,
                booking.CreatedAt,
                booking.CancelledAt))
            .ToListAsync();
    }

    /// <summary>The whole table, for proving a refused request changed nothing anywhere.</summary>
    private async Task<IReadOnlyList<StoredBooking>> AllBookingsAsync()
    {
        await using var context = _database.CreateDbContext();

        return await context
            .Bookings
            .AsNoTracking()
            .OrderBy(booking => booking.Id)
            .Select(booking => new StoredBooking(
                booking.Id,
                booking.RoomId,
                booking.BookerName,
                booking.StartAt,
                booking.EndAt,
                booking.CreatedAt,
                booking.CancelledAt))
            .ToListAsync();
    }

    /// <summary>One booking row as the database holds it; record equality makes a whole-table comparison exact.</summary>
    private sealed record StoredBooking(
        int Id,
        int RoomId,
        string BookerName,
        DateTime StartAt,
        DateTime EndAt,
        DateTime CreatedAt,
        DateTime? CancelledAt);
}
