using System.Globalization;
using System.Linq.Expressions;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Riva.Api.Models;
using Xunit;

namespace Riva.Api.Tests.Controllers;

/// <summary>
/// Proves creation end to end: a real HTTP request against the fixture's migrated database, with the rows a
/// test reads back through EF Core as the evidence for what was stored. Rejections are asserted as a 400
/// with field errors, which is also the proof that the API validates before the database sees the payload —
/// every rule tested here is a schema constraint as well, so a request that reached SQLite would answer 500
/// instead. Every test asks for its own day, so the database the class shares cannot leak one test's
/// bookings into another's assertions.
/// </summary>
public sealed class CreateBookingEndpointTests : IClassFixture<RivaApiFixture>
{
    private static int _nextDayOffset;

    private readonly RivaApiFixture _database;
    private readonly HttpClient _client;

    public CreateBookingEndpointTests(RivaApiFixture database)
    {
        _database = database;
        _client = database.CreateClient();
    }

    [Fact]
    public async Task Valid_request_answers_201_with_the_booking_its_location_and_the_persisted_row()
    {
        var dayStart = NextDayStart();
        var startAt = dayStart.AddHours(10);
        var endAt = dayStart.AddMinutes(645);

        var response = await PostAsync(new
        {
            bookerName = "Ada Lovelace",
            roomId = 2,
            startAt = Wire(startAt),
            endAt = Wire(endAt),
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var created = document.RootElement;
        var id = created.GetProperty("id").GetInt32();

        Assert.True(id > 0, "the created booking must carry its identity");
        Assert.Equal(2, created.GetProperty("roomId").GetInt32());
        Assert.Equal("Room B", created.GetProperty("roomName").GetString());
        Assert.Equal("Ada Lovelace", created.GetProperty("bookerName").GetString());
        Assert.Equal(Wire(startAt), created.GetProperty("startAt").GetString());
        Assert.Equal(Wire(endAt), created.GetProperty("endAt").GetString());
        Assert.Equal(
            new[] { "bookerName", "endAt", "id", "roomId", "roomName", "startAt" },
            created.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal));
        Assert.Equal($"/api/bookings/{id}", response.Headers.Location?.OriginalString);

        await using var context = _database.CreateDbContext();
        var stored = await context.Bookings.SingleAsync(booking => booking.Id == id);

        Assert.Equal(2, stored.RoomId);
        Assert.Equal("Ada Lovelace", stored.BookerName);
        Assert.Equal(startAt, stored.StartAt);
        Assert.Equal(endAt, stored.EndAt);
        Assert.Equal(DateTimeKind.Utc, stored.StartAt.Kind);
        Assert.Equal(DateTimeKind.Utc, stored.EndAt.Kind);
        Assert.Null(stored.CancelledAt);
        Assert.Equal(1, await context.Bookings.CountAsync(BookingStartsIn(dayStart)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-15)]
    public async Task End_at_or_before_the_start_answers_400_keyed_to_endAt(int endOffsetMinutes)
    {
        var dayStart = NextDayStart();
        var startAt = dayStart.AddHours(10);

        var response = await PostAsync(new
        {
            bookerName = "Ada Lovelace",
            roomId = 1,
            startAt = Wire(startAt),
            endAt = Wire(startAt.AddMinutes(endOffsetMinutes)),
        });

        await AssertRejectedAsync(response, "endAt");
        await AssertNothingStoredAsync(dayStart);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(23)]
    public async Task Booking_ending_exactly_at_the_next_midnight_is_accepted(int startHour)
    {
        var dayStart = NextDayStart();

        var response = await PostAsync(new
        {
            bookerName = "Ada Lovelace",
            roomId = 1,
            startAt = Wire(dayStart.AddHours(startHour)),
            endAt = Wire(dayStart.AddDays(1)),
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task Booking_ending_at_the_last_instant_of_its_utc_day_is_accepted()
    {
        var dayStart = NextDayStart();
        var lastInstantOfDay = dayStart.AddDays(1).AddTicks(-1);

        var response = await PostAsync(new
        {
            bookerName = "Ada Lovelace",
            roomId = 1,
            startAt = Wire(dayStart),
            endAt = lastInstantOfDay.ToString(
                "yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'",
                CultureInfo.InvariantCulture),
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(90)]
    public async Task Booking_ending_after_the_utc_day_of_its_start_answers_400_keyed_to_endAt(
        int minutesPastMidnight)
    {
        var dayStart = NextDayStart();

        var response = await PostAsync(new
        {
            bookerName = "Ada Lovelace",
            roomId = 1,
            startAt = Wire(dayStart.AddHours(23)),
            endAt = Wire(dayStart.AddDays(1).AddMinutes(minutesPastMidnight)),
        });

        await AssertRejectedAsync(response, "endAt");
        await AssertNothingStoredAsync(dayStart);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\t")]
    [InlineData("\u00A0")]
    [InlineData("\u3000")]
    public async Task Blank_booker_name_answers_400_keyed_to_bookerName(string bookerName)
    {
        var dayStart = NextDayStart();

        var response = await PostAsync(new
        {
            bookerName,
            roomId = 1,
            startAt = Wire(dayStart.AddHours(10)),
            endAt = Wire(dayStart.AddHours(11)),
        });

        await AssertRejectedAsync(response, "bookerName");
        await AssertNothingStoredAsync(dayStart);
    }

    [Theory]
    [InlineData(140, true)]
    [InlineData(141, false)]
    public async Task Booker_name_length_boundary_is_140_characters(int length, bool accepted)
    {
        var dayStart = NextDayStart();

        var response = await PostAsync(new
        {
            bookerName = new string('a', length),
            roomId = 1,
            startAt = Wire(dayStart.AddHours(10)),
            endAt = Wire(dayStart.AddHours(11)),
        });

        if (accepted)
        {
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);

            return;
        }

        await AssertRejectedAsync(response, "bookerName");
        await AssertNothingStoredAsync(dayStart);
    }

    [Fact]
    public async Task Booker_name_length_is_counted_in_utf16_code_units_so_astral_characters_count_double()
    {
        // 70 astral characters fill the 140 units the API allows, 71 do not. Counting code units is never
        // looser than the schema's length() (code points), so nothing the API accepts can fail the INSERT.
        var acceptedDay = NextDayStart();
        var accepted = await PostAsync(new
        {
            bookerName = string.Concat(Enumerable.Repeat("\U0001F600", 70)),
            roomId = 1,
            startAt = Wire(acceptedDay.AddHours(10)),
            endAt = Wire(acceptedDay.AddHours(11)),
        });

        Assert.Equal(HttpStatusCode.Created, accepted.StatusCode);

        var rejectedDay = NextDayStart();
        var rejected = await PostAsync(new
        {
            bookerName = string.Concat(Enumerable.Repeat("\U0001F600", 71)),
            roomId = 1,
            startAt = Wire(rejectedDay.AddHours(10)),
            endAt = Wire(rejectedDay.AddHours(11)),
        });

        await AssertRejectedAsync(rejected, "bookerName");
        await AssertNothingStoredAsync(rejectedDay);
    }

    [Fact]
    public async Task Booker_name_is_stored_without_surrounding_whitespace()
    {
        var dayStart = NextDayStart();

        var response = await PostAsync(new
        {
            bookerName = "  Ada Lovelace  ",
            roomId = 1,
            startAt = Wire(dayStart.AddHours(10)),
            endAt = Wire(dayStart.AddHours(11)),
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("Ada Lovelace", document.RootElement.GetProperty("bookerName").GetString());

        var id = document.RootElement.GetProperty("id").GetInt32();
        await using var context = _database.CreateDbContext();
        Assert.Equal("Ada Lovelace", (await context.Bookings.SingleAsync(booking => booking.Id == id)).BookerName);
    }

    [Theory]
    [InlineData("Ada\u0000Lovelace")]
    [InlineData("Ada\tLovelace")]
    [InlineData("Ada\nLovelace")]
    [InlineData("Ada\rLovelace")]
    [InlineData("Ada\u007FLovelace")]
    [InlineData("Ada\u0085Lovelace")]
    public async Task Booker_name_with_control_characters_answers_400_keyed_to_bookerName(string bookerName)
    {
        var dayStart = NextDayStart();

        var response = await PostAsync(new
        {
            bookerName,
            roomId = 1,
            startAt = Wire(dayStart.AddHours(10)),
            endAt = Wire(dayStart.AddHours(11)),
        });

        await AssertRejectedAsync(response, "bookerName");
        await AssertNothingStoredAsync(dayStart);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(9999)]
    public async Task Unknown_room_answers_404_problem_details_with_the_room_not_found_code(int roomId)
    {
        var dayStart = NextDayStart();

        var response = await PostAsync(new
        {
            bookerName = "Ada Lovelace",
            roomId,
            startAt = Wire(dayStart.AddHours(10)),
            endAt = Wire(dayStart.AddHours(11)),
        });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(404, problem.RootElement.GetProperty("status").GetInt32());
        Assert.Equal("room_not_found", problem.RootElement.GetProperty("code").GetString());

        await AssertNothingStoredAsync(dayStart);
    }

    [Fact]
    public async Task Several_invalid_fields_are_reported_together_in_one_camelCase_body()
    {
        var dayStart = NextDayStart();

        var response = await PostAsync(new
        {
            bookerName = "  ",
            roomId = 1,
            startAt = Wire(dayStart.AddHours(11)),
            endAt = Wire(dayStart.AddHours(10)),
        });

        await AssertRejectedAsync(response, "bookerName", "endAt");
        await AssertNothingStoredAsync(dayStart);
    }

    [Fact]
    public async Task Empty_body_reports_every_required_field_by_its_camelCase_wire_name()
    {
        var response = await PostJsonAsync("{}");

        await AssertRejectedAsync(response, "bookerName", "roomId", "startAt", "endAt");
    }

    [Fact]
    public async Task Validation_wins_over_the_room_lookup()
    {
        // An unusable payload that also names a missing room is a 400 naming the field, not a 404: the
        // request is rejected before any query runs.
        var dayStart = NextDayStart();

        var response = await PostAsync(new
        {
            bookerName = "",
            roomId = 9999,
            startAt = Wire(dayStart.AddHours(10)),
            endAt = Wire(dayStart.AddHours(11)),
        });

        await AssertRejectedAsync(response, "bookerName");
        await AssertNothingStoredAsync(dayStart);
    }

    [Fact]
    public async Task Offset_bearing_instants_are_normalised_to_utc_before_storage()
    {
        var dayStart = NextDayStart();
        var date = dayStart.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        var response = await PostAsync(new
        {
            bookerName = "Ada Lovelace",
            roomId = 3,
            startAt = $"{date}T12:00:00+02:00",
            endAt = $"{date}T08:00:00-05:00",
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var created = document.RootElement;

        Assert.Equal($"{date}T10:00:00Z", created.GetProperty("startAt").GetString());
        Assert.Equal($"{date}T13:00:00Z", created.GetProperty("endAt").GetString());

        var id = created.GetProperty("id").GetInt32();
        await using var context = _database.CreateDbContext();
        var stored = await context.Bookings.SingleAsync(booking => booking.Id == id);

        Assert.Equal(dayStart.AddHours(10), stored.StartAt);
        Assert.Equal(dayStart.AddHours(13), stored.EndAt);
        Assert.Equal(DateTimeKind.Utc, stored.StartAt.Kind);
        Assert.Equal(DateTimeKind.Utc, stored.EndAt.Kind);
    }

    [Fact]
    public async Task Offset_bearing_instant_is_judged_by_its_utc_day_not_by_its_wall_clock_day()
    {
        // 00:30 and 03:00 on the next local date at +02:00 are 22:30 and 01:00 UTC, so the booking starts on
        // the day before its wall-clock date and ends past that UTC day. Read as local wall-clock times it
        // would have been a legal single-day booking, so rejecting it proves normalisation comes first.
        var dayStart = NextDayStart();
        var wallClockDate = dayStart.AddDays(1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        var response = await PostAsync(new
        {
            bookerName = "Ada Lovelace",
            roomId = 1,
            startAt = $"{wallClockDate}T00:30:00+02:00",
            endAt = $"{wallClockDate}T03:00:00+02:00",
        });

        await AssertRejectedAsync(response, "endAt");
        await AssertNothingStoredAsync(dayStart);
    }

    [Fact]
    public async Task Offset_bearing_instant_inside_one_utc_day_is_accepted_when_its_wall_clock_spans_two()
    {
        // 22:00 at -05:00 is 03:00 UTC the next day, and 01:00 the following local date is 06:00 UTC of that
        // same day: one UTC day, two wall-clock dates.
        var dayStart = NextDayStart();
        var localDate = dayStart.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var nextLocalDate = dayStart.AddDays(1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        var response = await PostAsync(new
        {
            bookerName = "Ada Lovelace",
            roomId = 2,
            startAt = $"{localDate}T22:00:00-05:00",
            endAt = $"{nextLocalDate}T01:00:00-05:00",
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task Booking_on_the_last_representable_utc_day_is_accepted()
    {
        // The last day has no next midnight, so the day rule clamps its window instead of adding a day; without
        // that clamp the request throws, and this is the only case that reaches it. The interval ends one second
        // before the day does, because the wire format has no value beyond DateTime.MaxValue to offer.
        var response = await PostAsync(new
        {
            bookerName = "Ada Lovelace",
            roomId = 1,
            startAt = "9999-12-31T22:00:00Z",
            endAt = "9999-12-31T23:59:59Z",
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var created = document.RootElement;
        Assert.Equal("9999-12-31T22:00:00Z", created.GetProperty("startAt").GetString());
        Assert.Equal("9999-12-31T23:59:59Z", created.GetProperty("endAt").GetString());

        var id = created.GetProperty("id").GetInt32();
        await using var context = _database.CreateDbContext();
        var stored = await context.Bookings.SingleAsync(booking => booking.Id == id);

        Assert.Equal(new DateTime(9999, 12, 31, 22, 0, 0, DateTimeKind.Utc), stored.StartAt);
        Assert.Equal(new DateTime(9999, 12, 31, 23, 59, 59, DateTimeKind.Utc), stored.EndAt);
    }

    [Theory]
    [InlineData("2030-06-01T10:00:00")]
    [InlineData("2030-06-01 10:00:00Z")]
    [InlineData("2030-06-01T10:00Z")]
    [InlineData("2030-01-01T10:00:00.12345678Z")]
    [InlineData("2030-02-30T10:00:00Z")]
    [InlineData("9999-12-31T23:00:00-05:00")]
    [InlineData("0001-01-01T00:00:00+05:00")]
    [InlineData("not-a-time")]
    public async Task Unusable_start_instant_answers_400_keyed_to_startAt(string startAt)
    {
        var response = await PostAsync(new
        {
            bookerName = "Ada Lovelace",
            roomId = 1,
            startAt,
            endAt = "2030-06-01T11:00:00Z",
        });

        await AssertRejectedAsync(response, "startAt");
    }

    [Fact]
    public async Task End_instant_without_an_offset_answers_400_keyed_to_endAt()
    {
        var response = await PostAsync(new
        {
            bookerName = "Ada Lovelace",
            roomId = 1,
            startAt = "2030-06-01T10:00:00Z",
            endAt = "2030-06-01T11:00:00",
        });

        await AssertRejectedAsync(response, "endAt");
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

    private static Expression<Func<Booking, bool>> BookingStartsIn(DateTime dayStart)
    {
        var dayEnd = dayStart.AddDays(1);

        return booking => booking.StartAt >= dayStart && booking.StartAt < dayEnd;
    }

    private Task<HttpResponseMessage> PostAsync(object body)
    {
        return _client.PostAsJsonAsync("/api/bookings", body);
    }

    private Task<HttpResponseMessage> PostJsonAsync(string json)
    {
        return _client.PostAsync(
            "/api/bookings",
            new StringContent(json, Encoding.UTF8, "application/json"));
    }

    private async Task AssertNothingStoredAsync(DateTime dayStart)
    {
        // Windows a day either side of the expected one so a row stored under a wrongly normalised instant
        // cannot hide outside the window. The class's days are ten apart, so no other test's row is in it.
        var windowStart = dayStart.AddDays(-1);
        var windowEnd = dayStart.AddDays(2);

        await using var context = _database.CreateDbContext();

        Assert.Equal(
            0,
            await context.Bookings.CountAsync(booking =>
                booking.StartAt >= windowStart && booking.StartAt < windowEnd));
    }

    /// <summary>
    /// Asserts the RFC 7807 shape of a rejected request: a 400 whose <c>errors</c> member is keyed by exactly
    /// the expected camelCase wire names, with at least one message each, plus the machine-readable code.
    /// </summary>
    private static async Task AssertRejectedAsync(HttpResponseMessage response, params string[] expectedFields)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = problem.RootElement;

        Assert.Equal(400, root.GetProperty("status").GetInt32());
        Assert.Equal("validation_failed", root.GetProperty("code").GetString());

        var errors = root.GetProperty("errors");
        var actualFields = errors.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal);

        Assert.Equal(expectedFields.Order(StringComparer.Ordinal), actualFields);

        foreach (var field in expectedFields)
        {
            Assert.NotEmpty(errors.GetProperty(field).EnumerateArray());
        }
    }
}
