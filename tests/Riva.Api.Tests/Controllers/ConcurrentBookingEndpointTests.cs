using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Riva.Api.Data;
using Xunit;

namespace Riva.Api.Tests.Controllers;

/// <summary>
/// Proves the overlap rule holds when requests arrive together, which is the one case a sequential check
/// cannot cover: two requests that both read an empty room before either writes. Creation runs its overlap
/// check and its insert inside one serializable transaction, which SQLite starts as a write transaction, so
/// the pair is serialised — the second request waits, then finds the first one's row and answers 409. Every
/// pair here is released through a <see cref="Barrier" /> so both requests really are in flight at once over
/// HTTP, and each attempt owns its own day, so the assertions about "the rows of this request" cannot see
/// another test's work. The busy cases hold SQLite's write lock from a second connection: one proves a
/// blocked request waits for the writer ahead of it and still succeeds, the other proves a wait that cannot
/// be completed answers 503 with a retry hint instead of a 500. A last test reads the write-lock wait off a
/// connection the application itself opened, which is the only place Microsoft.Data.Sqlite can be told about
/// it.
/// </summary>
public sealed class ConcurrentBookingEndpointTests : IClassFixture<RivaApiFixture>
{
    /// <summary>How many times a racing pair is repeated; every repetition needs to behave the same way.</summary>
    private const int PairAttempts = 8;

    private const int BurstSize = 16;

    private static readonly TimeSpan BlockingHold = TimeSpan.FromMilliseconds(400);

    /// <summary>The default is thirty seconds; one is enough to prove the mapping without stalling the suite.</summary>
    private static readonly TimeSpan ShortCommandTimeout = TimeSpan.FromSeconds(1);

    private static int _nextDayOffset;

    private readonly RivaApiFixture _database;
    private readonly HttpClient _client;

    public ConcurrentBookingEndpointTests(RivaApiFixture database)
    {
        _database = database;
        _client = database.CreateClient();
    }

    /// <summary>
    /// The assessment's headline scenario, repeated: two identical requests for one room arrive together and
    /// exactly one is created. The row count proves the loser did not slip past the check, and the loser's
    /// body proves it was told which booking holds the slot.
    /// </summary>
    [Fact]
    public async Task Concurrent_identical_requests_create_one_booking()
    {
        for (var attempt = 0; attempt < PairAttempts; attempt++)
        {
            var dayStart = NextDayStart();
            var roomId = (attempt % 3) + 1;
            var startAt = dayStart.AddHours(10);
            var endAt = dayStart.AddHours(11);

            var responses = await PostTogetherAsync(
                new BookingRequest("Ada Lovelace", roomId, startAt, endAt),
                new BookingRequest("Grace Hopper", roomId, startAt, endAt));

            await AssertOneWinnerAndOneConflictAsync(responses);
            Assert.Equal(1, await CountStoredAsync(roomId, dayStart));
        }
    }

    /// <summary>
    /// The losing request is a conflict whichever of the two shapes wins: with different intervals either
    /// request can take the write lock first, so the pair is repeated and the invariant asserted every time
    /// is that the request that did not create a booking received the 409 naming the one that did.
    /// </summary>
    [Theory]
    [InlineData(600, 660, 630, 690)] // 10:00-11:00 against 10:30-11:30
    [InlineData(600, 660, 600, 630)] // 10:00-11:00 against 10:00-10:30, the same start instant
    [InlineData(600, 720, 630, 690)] // 10:00-12:00 against 10:30-11:30, containing it
    public async Task Concurrent_overlapping_requests_create_one_booking(
        int firstStartOffsetMinutes,
        int firstEndOffsetMinutes,
        int secondStartOffsetMinutes,
        int secondEndOffsetMinutes)
    {
        for (var attempt = 0; attempt < PairAttempts; attempt++)
        {
            var dayStart = NextDayStart();
            var roomId = (attempt % 3) + 1;

            var responses = await PostTogetherAsync(
                new BookingRequest(
                    "Ada Lovelace",
                    roomId,
                    dayStart.AddMinutes(firstStartOffsetMinutes),
                    dayStart.AddMinutes(firstEndOffsetMinutes)),
                new BookingRequest(
                    "Grace Hopper",
                    roomId,
                    dayStart.AddMinutes(secondStartOffsetMinutes),
                    dayStart.AddMinutes(secondEndOffsetMinutes)));

            await AssertOneWinnerAndOneConflictAsync(responses);
            Assert.Equal(1, await CountStoredAsync(roomId, dayStart));
        }
    }

    /// <summary>
    /// Every request in the burst wants the same slot, so fifteen of them lose. A busy or constraint failure
    /// escaping as a 500 — or a second row surviving — fails this; the only statuses allowed are the two the
    /// contract names.
    /// </summary>
    [Fact]
    public async Task A_burst_of_overlapping_requests_answers_only_201_and_409()
    {
        var dayStart = NextDayStart();
        var startAt = dayStart.AddHours(10);
        var endAt = dayStart.AddHours(11);

        var responses = await Task.WhenAll(Enumerable
            .Range(0, BurstSize)
            .Select(index => Task.Run(() => PostAsync(
                new BookingRequest($"Booker {index}", 1, startAt, endAt)))));

        var statuses = responses.Select(response => (int)response.StatusCode).ToArray();

        Assert.Equal(1, statuses.Count(status => status == (int)HttpStatusCode.Created));
        Assert.Equal(BurstSize - 1, statuses.Count(status => status == (int)HttpStatusCode.Conflict));
        Assert.Equal(new[] { 201, 409 }, statuses.Distinct().OrderBy(status => status));
        Assert.Equal(1, await CountStoredAsync(1, dayStart));
    }

    /// <summary>
    /// A request that finds SQLite's write lock held does not answer while the lock is held: it queues behind
    /// the writer and creates the booking once the writer commits. The in-flight assertion is what makes this
    /// evidence rather than a coincidence — a request that failed fast with a busy error would have completed
    /// long before the lock was released.
    /// </summary>
    [Fact]
    public async Task A_blocked_create_waits_for_the_writer_ahead_of_it()
    {
        var dayStart = NextDayStart();
        var startAt = dayStart.AddHours(10);
        var endAt = dayStart.AddHours(11);

        await using var lockConnection = new SqliteConnection(_database.ConnectionString);
        await lockConnection.OpenAsync();
        await ExecuteAsync(lockConnection, "BEGIN IMMEDIATE;");

        var send = PostAsync(new BookingRequest("Ada Lovelace", 1, startAt, endAt));

        // Long enough that an in-process request has reached its write transaction, short enough to stay
        // inside the timeout the application configures.
        await Task.Delay(BlockingHold);

        Assert.False(
            send.IsCompleted,
            "The create request answered while another connection held SQLite's write lock, so it did not "
            + "wait for the writer ahead of it.");

        await ExecuteAsync(lockConnection, "COMMIT;");

        var response = await send;

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal(1, await CountStoredAsync(1, dayStart));
    }

    /// <summary>
    /// A wait that cannot be completed before the connection gives up still must not become a 500. The outcome
    /// of the request is unknown at that point, so the honest answer is a retryable 503 with a code the client
    /// can switch on, and nothing is written. The connection's command timeout — how long Microsoft.Data.Sqlite
    /// keeps retrying a busy statement — is lowered to one second here so the wait is bounded without the test
    /// paying the thirty-second default.
    /// </summary>
    [Fact]
    public async Task A_request_whose_write_wait_expires_answers_503_and_persists_nothing()
    {
        var dayStart = NextDayStart();
        var startAt = dayStart.AddHours(10);
        var endAt = dayStart.AddHours(11);

        // Only the timeouts change: the data source is still this fixture's database. The busy timeout is the
        // wait SQLite performs inside one attempt and the command timeout bounds the driver's retries, so both
        // come down; the default pair would keep the request waiting for its thirty-second command timeout.
        // Pooling is off so this host leaves no pooled handle behind: the fixture deletes the file it owns and
        // clears only its own pool.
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

        var response = await client.PostAsJsonAsync(
            "/api/bookings",
            Payload(new BookingRequest("Ada Lovelace", 1, startAt, endAt)));

        await ExecuteAsync(lockConnection, "COMMIT;");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(TimeSpan.FromSeconds(1), response.Headers.RetryAfter?.Delta);

        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(503, problem.RootElement.GetProperty("status").GetInt32());
        Assert.Equal("database_busy", problem.RootElement.GetProperty("code").GetString());

        Assert.Equal(0, await CountStoredAsync(1, dayStart));
    }

    /// <summary>
    /// Microsoft.Data.Sqlite opens every connection with no write-lock wait, and neither the connection string
    /// nor the provider's options builder can set one, so the application has to do it when the connection
    /// opens. This reads the value back from a connection the application itself opened, which is what makes
    /// the interceptor — not just its configuration — the thing under test.
    /// </summary>
    [Fact]
    public async Task The_application_opens_connections_with_the_configured_busy_timeout()
    {
        using var application = _database.CreateApplication(new Dictionary<string, string?>
        {
            [DatabaseConfiguration.BusyTimeoutMillisecondsKey] = "250",
        });

        await using var scope = application.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<BookingDbContext>();
        await context.Database.OpenConnectionAsync();

        await using var command = context.Database.GetDbConnection().CreateCommand();
        command.CommandText = "PRAGMA busy_timeout;";

        Assert.Equal(250L, Convert.ToInt64(await command.ExecuteScalarAsync(), CultureInfo.InvariantCulture));
    }

    /// <summary>
    /// Exactly one 201 and one 409, the conflict naming the booking that was created rather than the request
    /// that was refused — which is what each request is told regardless of which of the two won.
    /// </summary>
    private static async Task AssertOneWinnerAndOneConflictAsync(
        IReadOnlyList<HttpResponseMessage> responses)
    {
        Assert.Equal(
            new[] { 201, 409 },
            responses.Select(response => (int)response.StatusCode).OrderBy(status => status));

        var created = responses.Single(response => response.StatusCode == HttpStatusCode.Created);
        var refused = responses.Single(response => response.StatusCode == HttpStatusCode.Conflict);

        using var createdBody = await ReadJsonAsync(created);
        var createdId = createdBody.RootElement.GetProperty("id").GetInt32();

        Assert.Equal("application/problem+json", refused.Content.Headers.ContentType?.MediaType);

        using var problem = await ReadJsonAsync(refused);
        Assert.Equal("booking_conflict", problem.RootElement.GetProperty("code").GetString());
        Assert.Equal(createdId, problem.RootElement.GetProperty("booking").GetProperty("id").GetInt32());
    }

    /// <summary>
    /// Sends every request at once. The barrier is released before any request is sent: a rendezvous inside
    /// the server would hold both requests while they queue on SQLite's single write lock, which turns the
    /// contention being tested into a timeout.
    /// </summary>
    private async Task<IReadOnlyList<HttpResponseMessage>> PostTogetherAsync(
        BookingRequest first,
        BookingRequest second)
    {
        using var gate = new Barrier(2);

        var sends = new[] { first, second }
            .Select(request => Task.Run(async () =>
            {
                gate.SignalAndWait();

                return await PostAsync(request);
            }))
            .ToArray();

        return await Task.WhenAll(sends);
    }

    private Task<HttpResponseMessage> PostAsync(BookingRequest booking)
    {
        return _client.PostAsJsonAsync("/api/bookings", Payload(booking));
    }

    private static object Payload(BookingRequest booking)
    {
        return new
        {
            bookerName = booking.BookerName,
            roomId = booking.RoomId,
            startAt = Wire(booking.StartAt),
            endAt = Wire(booking.EndAt),
        };
    }

    /// <summary>A day no other test uses: the class shares one database, so each attempt owns its day.</summary>
    private static DateTime NextDayStart()
    {
        var day = new DateOnly(2050, 1, 1).AddDays(10 * Interlocked.Increment(ref _nextDayOffset));

        return day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
    }

    /// <summary>The same instant with seven fractional digits, so a tick is representable on the wire.</summary>
    private static string Wire(DateTime instant)
    {
        return instant.ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'", CultureInfo.InvariantCulture);
    }

    private static async Task<JsonDocument> ReadJsonAsync(HttpResponseMessage response)
    {
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync());
    }

    /// <summary>Active bookings of one room on one day — one per accepted request, nothing for a refusal.</summary>
    private async Task<int> CountStoredAsync(int roomId, DateTime dayStart)
    {
        var dayEnd = dayStart.AddDays(1);

        await using var context = _database.CreateDbContext();

        return await context.Bookings.CountAsync(booking =>
            booking.RoomId == roomId
            && booking.CancelledAt == null
            && booking.StartAt >= dayStart
            && booking.StartAt < dayEnd);
    }

    private static async Task ExecuteAsync(SqliteConnection connection, string statement)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = statement;
        await command.ExecuteNonQueryAsync();
    }

    /// <summary>One create-booking request as the tests send it.</summary>
    private sealed record BookingRequest(string BookerName, int RoomId, DateTime StartAt, DateTime EndAt);
}
