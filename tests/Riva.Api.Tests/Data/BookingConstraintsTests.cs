using System.Globalization;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Riva.Api.Data;
using Riva.Api.Models;
using Xunit;

namespace Riva.Api.Tests.Data;

/// <summary>
/// Exercises the invariants the migrated SQLite schema enforces on its own, independently of EF Core or any
/// controller. Each test asserts against the DDL the fixture database actually holds, and half of them go
/// further by inserting with raw SQL so the statement never passes through EF Core at all. The class shares
/// one database with its own tests, so each test creates a uniquely named room and scopes its row counts to
/// that room. Overlap beyond an identical start instant is not expressible in SQLite and is covered by
/// RIVA-7/RIVA-8.
/// </summary>
public sealed class BookingConstraintsTests : IClassFixture<RivaApiFixture>, IDisposable
{
    private const int SqliteConstraint = 19;
    private const int SqliteConstraintCheck = 275;
    private const int SqliteConstraintUnique = 2067;

    /// <summary>
    /// The Unicode White_Space property: the 25 code points <see cref="char.IsWhiteSpace" /> recognises and the
    /// set <c>CK_Bookings_BookerName_NotBlank</c> has to spell out for SQLite's <c>char()</c>. It is written out
    /// here as the specification the constraint is checked against, not as a sample of it — the theory below is
    /// generated from every entry, so dropping one code point from the SQL makes its case fail.
    /// </summary>
    private static readonly int[] WhiteSpaceCodePoints =
    [
        0x0009, // CHARACTER TABULATION
        0x000A, // LINE FEED
        0x000B, // LINE TABULATION
        0x000C, // FORM FEED
        0x000D, // CARRIAGE RETURN
        0x0020, // SPACE
        0x0085, // NEXT LINE
        0x00A0, // NO-BREAK SPACE
        0x1680, // OGHAM SPACE MARK
        0x2000, // EN QUAD
        0x2001, // EM QUAD
        0x2002, // EN SPACE
        0x2003, // EM SPACE
        0x2004, // THREE-PER-EM SPACE
        0x2005, // FOUR-PER-EM SPACE
        0x2006, // SIX-PER-EM SPACE
        0x2007, // FIGURE SPACE
        0x2008, // PUNCTUATION SPACE
        0x2009, // THIN SPACE
        0x200A, // HAIR SPACE
        0x2028, // LINE SEPARATOR
        0x2029, // PARAGRAPH SEPARATOR
        0x202F, // NARROW NO-BREAK SPACE
        0x205F, // MEDIUM MATHEMATICAL SPACE
        0x3000, // IDEOGRAPHIC SPACE
    ];

    private static int _roomSequence;

    private readonly RivaApiFixture _database;
    private readonly SqliteConnection _connection;

    public BookingConstraintsTests(RivaApiFixture database)
    {
        _database = database;

        // The raw path bypasses EF Core entirely, which is what the direct-insert tests are about.
        _connection = new SqliteConnection(database.ConnectionString);
        _connection.Open();
    }

    public void Dispose()
    {
        _connection.Dispose();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-30)]
    public async Task Booking_whose_end_is_not_after_its_start_is_rejected(int endOffsetMinutes)
    {
        var room = await AddRoomAsync();
        var startAt = Instant(10);

        var error = await Assert.ThrowsAsync<DbUpdateException>(() => AddBookingAsync(
            room.Id,
            "Ada Lovelace",
            startAt,
            startAt.AddMinutes(endOffsetMinutes)));

        var constraint = ConstraintError(error);
        Assert.Equal(SqliteConstraint, constraint.SqliteErrorCode);
        Assert.Equal(SqliteConstraintCheck, constraint.SqliteExtendedErrorCode);
        Assert.Contains(
            "CHECK constraint failed: CK_Bookings_EndAt_After_StartAt",
            constraint.Message,
            StringComparison.Ordinal);
        Assert.Equal(0L, await CountBookingsAsync(room.Id));
    }

    [Fact]
    public async Task Booking_ending_after_its_start_is_persisted()
    {
        var room = await AddRoomAsync();
        var startAt = Instant(10);

        await AddBookingAsync(room.Id, "Ada Lovelace", startAt, startAt.AddTicks(1));

        Assert.Equal(1L, await CountBookingsAsync(room.Id));
    }

    /// <summary>
    /// One case per member of the Unicode White_Space property (plus the empty string and the mixed samples),
    /// so the constraint is proven to cover the whole set rather than the code points a sample happened to name.
    /// </summary>
    public static TheoryData<string> WhitespaceCodePoints
    {
        get
        {
            var data = new TheoryData<string>();

            foreach (var codePoint in WhiteSpaceCodePoints)
            {
                data.Add(char.ConvertFromUtf32(codePoint));
            }

            return data;
        }
    }

    [Fact]
    public void WhiteSpace_code_points_are_the_unicode_white_space_property()
    {
        // The data above is the yardstick every whitespace case is judged by, so it is pinned to the framework's
        // own definition instead of being trusted as written: exactly the code points char.IsWhiteSpace reports.
        var framework = Enumerable
            .Range(0, char.MaxValue + 1)
            .Where(value => char.IsWhiteSpace((char)value));

        Assert.Equal(framework, WhiteSpaceCodePoints);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   \t  ")]
    [InlineData("\r\n")]
    [MemberData(nameof(WhitespaceCodePoints))]
    public async Task Blank_booker_name_is_rejected(string bookerName)
    {
        var room = await AddRoomAsync();

        var error = await Assert.ThrowsAsync<DbUpdateException>(() => AddBookingAsync(
            room.Id,
            bookerName,
            Instant(10),
            Instant(11)));

        var constraint = ConstraintError(error);
        Assert.Equal(SqliteConstraintCheck, constraint.SqliteExtendedErrorCode);
        Assert.Contains(
            "CHECK constraint failed: CK_Bookings_BookerName_NotBlank",
            constraint.Message,
            StringComparison.Ordinal);
        Assert.Equal(0L, await CountBookingsAsync(room.Id));
    }

    [Fact]
    public async Task Booker_name_longer_than_140_characters_is_rejected()
    {
        var room = await AddRoomAsync();

        var error = await Assert.ThrowsAsync<DbUpdateException>(() => AddBookingAsync(
            room.Id,
            new string('a', 141),
            Instant(10),
            Instant(11)));

        var constraint = ConstraintError(error);
        Assert.Equal(SqliteConstraintCheck, constraint.SqliteExtendedErrorCode);
        Assert.Contains(
            "CHECK constraint failed: CK_Bookings_BookerName_MaxLength",
            constraint.Message,
            StringComparison.Ordinal);
        Assert.Equal(0L, await CountBookingsAsync(room.Id));
    }

    [Fact]
    public async Task Booker_name_of_exactly_140_characters_is_persisted()
    {
        var room = await AddRoomAsync();
        var bookerName = new string('a', 140);

        await AddBookingAsync(room.Id, bookerName, Instant(10), Instant(11));

        await using var context = CreateContext();
        Assert.Equal(
            bookerName,
            await context.Bookings.Where(booking => booking.RoomId == room.Id)
                .Select(booking => booking.BookerName)
                .SingleAsync());
    }

    [Fact]
    public async Task Second_active_booking_at_the_same_instant_in_the_same_room_is_rejected()
    {
        var room = await AddRoomAsync();
        var startAt = Instant(10);
        await AddBookingAsync(room.Id, "Ada Lovelace", startAt, startAt.AddHours(1));

        // A different end proves the constraint is about the room and the start instant, not the row.
        var error = await Assert.ThrowsAsync<DbUpdateException>(() => AddBookingAsync(
            room.Id,
            "Grace Hopper",
            startAt,
            startAt.AddHours(2)));

        var constraint = ConstraintError(error);
        Assert.Equal(SqliteConstraint, constraint.SqliteErrorCode);
        Assert.Equal(SqliteConstraintUnique, constraint.SqliteExtendedErrorCode);
        Assert.Contains(
            "UNIQUE constraint failed: Bookings.RoomId, Bookings.StartAt",
            constraint.Message,
            StringComparison.Ordinal);
        Assert.Equal(1L, await CountBookingsAsync(room.Id));
    }

    [Fact]
    public async Task Active_bookings_at_the_same_instant_in_different_rooms_are_permitted()
    {
        var roomA = await AddRoomAsync();
        var roomB = await AddRoomAsync();
        var startAt = Instant(10);

        await AddBookingAsync(roomA.Id, "Ada Lovelace", startAt, startAt.AddHours(1));
        await AddBookingAsync(roomB.Id, "Grace Hopper", startAt, startAt.AddHours(1));

        Assert.Equal(1L, await CountBookingsAsync(roomA.Id));
        Assert.Equal(1L, await CountBookingsAsync(roomB.Id));
    }

    [Fact]
    public async Task Cancelling_a_booking_frees_its_start_instant()
    {
        var room = await AddRoomAsync();
        var startAt = Instant(10);
        var original = await AddBookingAsync(room.Id, "Ada Lovelace", startAt, startAt.AddHours(1));

        await using (var context = CreateContext())
        {
            var booking = await context.Bookings.SingleAsync(entity => entity.Id == original.Id);
            booking.CancelledAt = Instant(9);
            await context.SaveChangesAsync();
        }

        await AddBookingAsync(room.Id, "Grace Hopper", startAt, startAt.AddHours(1));

        Assert.Equal(2L, await CountBookingsAsync(room.Id));
        Assert.Equal(1L, await CountActiveBookingsAsync(room.Id));
    }

    [Fact]
    public async Task Direct_insert_violating_the_interval_or_name_rules_fails_with_a_constraint_error()
    {
        var room = await AddRoomAsync();
        const string intervalCheck = "CK_Bookings_EndAt_After_StartAt";
        const string blankCheck = "CK_Bookings_BookerName_NotBlank";
        const string lengthCheck = "CK_Bookings_BookerName_MaxLength";

        await AssertDirectInsertRejectedAsync(room.Id, "Ada Lovelace", Instant(10), Instant(10), intervalCheck);
        await AssertDirectInsertRejectedAsync(room.Id, "Ada Lovelace", Instant(10), Instant(9), intervalCheck);
        await AssertDirectInsertRejectedAsync(room.Id, string.Empty, Instant(10), Instant(11), blankCheck);
        await AssertDirectInsertRejectedAsync(room.Id, " \t ", Instant(10), Instant(11), blankCheck);
        await AssertDirectInsertRejectedAsync(room.Id, "\v", Instant(10), Instant(11), blankCheck);
        await AssertDirectInsertRejectedAsync(room.Id, "\u00a0", Instant(10), Instant(11), blankCheck);
        await AssertDirectInsertRejectedAsync(
            room.Id,
            new string('a', 141),
            Instant(10),
            Instant(11),
            lengthCheck);

        Assert.Equal(0L, await CountBookingsAsync(room.Id));
    }

    [Fact]
    public async Task Direct_insert_of_a_second_active_booking_at_the_same_instant_fails_with_a_constraint_error()
    {
        var room = await AddRoomAsync();
        var startAt = Instant(10);
        await AddBookingAsync(room.Id, "Ada Lovelace", startAt, startAt.AddHours(1));

        var error = await Assert.ThrowsAsync<SqliteException>(() => InsertBookingAsync(
            room.Id,
            "Grace Hopper",
            startAt,
            startAt.AddHours(2),
            cancelledAt: null));

        Assert.Equal(SqliteConstraint, error.SqliteErrorCode);
        Assert.Equal(SqliteConstraintUnique, error.SqliteExtendedErrorCode);
        Assert.Contains(
            "UNIQUE constraint failed: Bookings.RoomId, Bookings.StartAt",
            error.Message,
            StringComparison.Ordinal);
        Assert.Equal(1L, await CountBookingsAsync(room.Id));
    }

    [Fact]
    public async Task Direct_insert_of_the_same_instant_in_a_different_room_succeeds()
    {
        var roomA = await AddRoomAsync();
        var roomB = await AddRoomAsync();
        var startAt = Instant(10);

        await InsertBookingAsync(roomA.Id, "Ada Lovelace", startAt, startAt.AddHours(1), cancelledAt: null);
        await InsertBookingAsync(roomB.Id, "Grace Hopper", startAt, startAt.AddHours(1), cancelledAt: null);

        Assert.Equal(1L, await CountBookingsAsync(roomA.Id));
        Assert.Equal(1L, await CountBookingsAsync(roomB.Id));
    }

    [Fact]
    public async Task Direct_insert_of_cancelled_duplicates_at_the_same_instant_succeeds()
    {
        var room = await AddRoomAsync();
        var startAt = Instant(10);

        await InsertBookingAsync(room.Id, "Ada Lovelace", startAt, startAt.AddHours(1), cancelledAt: Instant(9));
        await InsertBookingAsync(room.Id, "Grace Hopper", startAt, startAt.AddHours(1), cancelledAt: Instant(9));
        await InsertBookingAsync(room.Id, "Alan Turing", startAt, startAt.AddHours(1), cancelledAt: null);

        Assert.Equal(3L, await CountBookingsAsync(room.Id));
    }

    [Fact]
    public async Task Generated_schema_declares_the_checks_and_the_partial_unique_index()
    {
        var schema = await ReadBookingSchemaAsync();

        var tableSql = Assert.Contains("Bookings", schema);
        Assert.Contains("CK_Bookings_EndAt_After_StartAt", tableSql, StringComparison.Ordinal);
        Assert.Contains("\"EndAt\" > \"StartAt\"", tableSql, StringComparison.Ordinal);
        Assert.Contains("CK_Bookings_BookerName_NotBlank", tableSql, StringComparison.Ordinal);
        Assert.Contains("CK_Bookings_BookerName_MaxLength", tableSql, StringComparison.Ordinal);

        var indexSql = Assert.Contains("IX_Bookings_RoomId_StartAt_Active", schema);
        Assert.Contains("UNIQUE INDEX", indexSql, StringComparison.Ordinal);
        Assert.Contains("\"CancelledAt\" IS NULL", indexSql, StringComparison.Ordinal);
    }

    private static DateTime Instant(int hour, int minute = 0)
    {
        return new DateTime(2026, 3, 2, hour, minute, 0, DateTimeKind.Utc);
    }

    /// <summary>A room name no other test in this class can collide with, since they share one database.</summary>
    private static string NextRoomName()
    {
        return $"Room {Interlocked.Increment(ref _roomSequence)}";
    }

    private BookingDbContext CreateContext()
    {
        return _database.CreateDbContext();
    }

    private async Task<Room> AddRoomAsync()
    {
        await using var context = CreateContext();
        var room = new Room { Name = NextRoomName() };
        context.Rooms.Add(room);
        await context.SaveChangesAsync();

        return room;
    }

    private async Task<Booking> AddBookingAsync(int roomId, string bookerName, DateTime startAt, DateTime endAt)
    {
        await using var context = CreateContext();
        var booking = new Booking
        {
            RoomId = roomId,
            BookerName = bookerName,
            StartAt = startAt,
            EndAt = endAt,
        };
        context.Bookings.Add(booking);
        await context.SaveChangesAsync();

        return booking;
    }

    private async Task AssertDirectInsertRejectedAsync(
        int roomId,
        string bookerName,
        DateTime startAt,
        DateTime endAt,
        string expectedConstraint)
    {
        var error = await Assert.ThrowsAsync<SqliteException>(() => InsertBookingAsync(
            roomId,
            bookerName,
            startAt,
            endAt,
            cancelledAt: null));

        Assert.Equal(SqliteConstraint, error.SqliteErrorCode);
        Assert.Equal(SqliteConstraintCheck, error.SqliteExtendedErrorCode);
        Assert.Contains($"constraint failed: {expectedConstraint}", error.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// Inserts a row with raw SQL so the statement never passes through EF Core: whatever happens next
    /// is the database's decision. Instants use the provider's own TEXT format via the value's
    /// <c>ToString("yyyy-MM-dd HH:mm:ss.FFFFFFF")</c> equivalent.
    /// </summary>
    private async Task<int> InsertBookingAsync(
        int roomId,
        string bookerName,
        DateTime startAt,
        DateTime endAt,
        DateTime? cancelledAt)
    {
        await using var command = _connection.CreateCommand();
        command.CommandText =
            """
            INSERT INTO "Bookings" ("RoomId", "BookerName", "StartAt", "EndAt", "CreatedAt", "CancelledAt")
            VALUES ($roomId, $bookerName, $startAt, $endAt, $createdAt, $cancelledAt);
            """;
        command.Parameters.AddWithValue("$roomId", roomId);
        command.Parameters.AddWithValue("$bookerName", bookerName);
        command.Parameters.AddWithValue("$startAt", ToSqliteText(startAt));
        command.Parameters.AddWithValue("$endAt", ToSqliteText(endAt));
        command.Parameters.AddWithValue("$createdAt", ToSqliteText(Instant(8)));
        command.Parameters.AddWithValue(
            "$cancelledAt",
            cancelledAt is null ? DBNull.Value : ToSqliteText(cancelledAt.Value));

        return await command.ExecuteNonQueryAsync();
    }

    /// <summary>Mirrors the format Microsoft.Data.Sqlite uses for <see cref="DateTime"/> TEXT values.</summary>
    private static string ToSqliteText(DateTime instant)
    {
        return instant.ToString("yyyy-MM-dd HH:mm:ss.FFFFFFF", CultureInfo.InvariantCulture);
    }

    private async Task<long> CountBookingsAsync(int roomId)
    {
        return await CountAsync(roomId, """SELECT COUNT(*) FROM "Bookings" WHERE "RoomId" = $roomId;""");
    }

    private async Task<long> CountActiveBookingsAsync(int roomId)
    {
        return await CountAsync(
            roomId,
            """SELECT COUNT(*) FROM "Bookings" WHERE "RoomId" = $roomId AND "CancelledAt" IS NULL;""");
    }

    private async Task<long> CountAsync(int roomId, string sql)
    {
        await using var command = _connection.CreateCommand();
        command.CommandText = sql;
        command.Parameters.AddWithValue("$roomId", roomId);

        return Convert.ToInt64(await command.ExecuteScalarAsync(), CultureInfo.InvariantCulture);
    }

    private async Task<Dictionary<string, string>> ReadBookingSchemaAsync()
    {
        await using var command = _connection.CreateCommand();
        command.CommandText =
            """
            SELECT "name", "sql" FROM sqlite_master
            WHERE "tbl_name" = 'Bookings' AND "sql" IS NOT NULL;
            """;

        var schema = new Dictionary<string, string>(StringComparer.Ordinal);
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            schema[reader.GetString(0)] = reader.GetString(1);
        }

        return schema;
    }

    private static SqliteException ConstraintError(DbUpdateException error)
    {
        return Assert.IsType<SqliteException>(error.InnerException);
    }
}
