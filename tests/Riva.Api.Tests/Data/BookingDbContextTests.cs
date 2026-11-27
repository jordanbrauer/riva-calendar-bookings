using System.Globalization;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Riva.Api.Data;
using Riva.Api.Models;
using Xunit;

namespace Riva.Api.Tests.Data;

/// <summary>
/// Exercises the EF Core model against a real SQLite engine. Schema creation uses <c>EnsureCreated</c> from
/// the same model the <c>InitialCreate</c> migration was scaffolded from, so the assertions stay about the
/// model and the constraints it produces; RIVA-4 replaces this with the migrated temp-file fixture.
/// </summary>
public sealed class BookingDbContextTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly DbContextOptions<BookingDbContext> _options;

    public BookingDbContextTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();
        _options = new DbContextOptionsBuilder<BookingDbContext>()
            .UseSqlite(_connection)
            .Options;

        using var context = CreateContext();
        context.Database.EnsureCreated();

        // HasData seeds the three production rooms; these tests own their rows, so start from empty.
        context.Rooms.ExecuteDelete();
    }

    public void Dispose()
    {
        _connection.Dispose();
    }

    [Fact]
    public async Task Room_persists_its_identity_and_display_name()
    {
        await using (var context = CreateContext())
        {
            context.Rooms.AddRange(new Room { Name = "Room A" }, new Room { Name = "Room B" });
            await context.SaveChangesAsync();
        }

        await using var reader = CreateContext();
        var rooms = await reader.Rooms.OrderBy(room => room.Id).ToListAsync();

        Assert.Equal(new[] { "Room A", "Room B" }, rooms.Select(room => room.Name));
        Assert.All(rooms, room => Assert.True(room.Id > 0));
        Assert.NotEqual(rooms[0].Id, rooms[1].Id);
    }

    [Fact]
    public async Task Duplicate_room_name_is_rejected_by_the_unique_index()
    {
        await using (var context = CreateContext())
        {
            context.Rooms.Add(new Room { Name = "Room A" });
            await context.SaveChangesAsync();
        }

        await using var duplicate = CreateContext();
        duplicate.Rooms.Add(new Room { Name = "Room A" });

        var error = await Assert.ThrowsAsync<DbUpdateException>(() => duplicate.SaveChangesAsync());

        Assert.Contains("UNIQUE", ConstraintError(error).Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Booking_persists_every_field_and_its_room_reference()
    {
        var room = await AddRoomAsync("Room A");
        var startAt = new DateTime(2026, 3, 2, 9, 0, 0, DateTimeKind.Utc);
        var endAt = startAt.AddHours(1);
        var createdAt = new DateTime(2026, 3, 1, 16, 30, 15, DateTimeKind.Utc).AddTicks(1234567);

        await using (var context = CreateContext())
        {
            context.Bookings.Add(new Booking
            {
                RoomId = room.Id,
                BookerName = "Ada Lovelace",
                StartAt = startAt,
                EndAt = endAt,
                CreatedAt = createdAt,
            });
            await context.SaveChangesAsync();
        }

        await using var reader = CreateContext();
        var booking = await reader.Bookings.Include(entity => entity.Room).SingleAsync();

        Assert.Equal(room.Id, booking.RoomId);
        Assert.Equal("Room A", booking.Room.Name);
        Assert.Equal("Ada Lovelace", booking.BookerName);
        Assert.Equal(startAt, booking.StartAt);
        Assert.Equal(DateTimeKind.Utc, booking.CreatedAt.Kind);
        Assert.Equal(endAt, booking.EndAt);
        Assert.Equal(createdAt, booking.CreatedAt);
        Assert.Null(booking.CancelledAt);
    }

    [Fact]
    public async Task Start_and_end_round_trip_as_utc_text_without_offsets()
    {
        var room = await AddRoomAsync("Room A");
        var startAt = new DateTime(2026, 3, 2, 23, 15, 30, DateTimeKind.Utc).AddTicks(9876543);
        var endAt = startAt.AddMinutes(45);
        var booking = new Booking
        {
            RoomId = room.Id,
            BookerName = "Grace Hopper",
            StartAt = startAt,
            EndAt = endAt,
        };

        await using (var context = CreateContext())
        {
            context.Bookings.Add(booking);
            await context.SaveChangesAsync();
        }

        await using var reader = CreateContext();
        var stored = await reader.Bookings.SingleAsync();

        Assert.Equal(DateTimeKind.Utc, stored.StartAt.Kind);
        Assert.Equal(DateTimeKind.Utc, stored.EndAt.Kind);
        Assert.Equal(startAt, stored.StartAt);
        Assert.Equal(endAt, stored.EndAt);

        var columns = await ReadStoredInstantColumnsAsync(reader, booking.Id);
        AssertStoredWithoutOffset(Assert.IsType<string>(columns.Start), startAt);
        AssertStoredWithoutOffset(Assert.IsType<string>(columns.End), endAt);
    }

    [Fact]
    public async Task Local_kind_is_normalised_to_utc_before_storage()
    {
        var room = await AddRoomAsync("Room A");
        var localStart = new DateTime(2026, 3, 2, 10, 0, 0, DateTimeKind.Local);
        var localEnd = new DateTime(2026, 3, 2, 11, 0, 0, DateTimeKind.Local);
        var booking = new Booking
        {
            RoomId = room.Id,
            BookerName = "Alan Turing",
            StartAt = localStart,
            EndAt = localEnd,
        };

        await using (var context = CreateContext())
        {
            context.Bookings.Add(booking);
            await context.SaveChangesAsync();
        }

        await using var reader = CreateContext();
        var stored = await reader.Bookings.SingleAsync();

        Assert.Equal(DateTimeKind.Utc, stored.StartAt.Kind);
        Assert.Equal(localStart.ToUniversalTime(), stored.StartAt);
        Assert.Equal(localEnd.ToUniversalTime(), stored.EndAt);

        var columns = await ReadStoredInstantColumnsAsync(reader, booking.Id);
        AssertStoredWithoutOffset(Assert.IsType<string>(columns.Start), localStart.ToUniversalTime());
    }

    [Fact]
    public async Task Cancelled_at_round_trips_as_utc_and_stays_nullable()
    {
        var room = await AddRoomAsync("Room A");
        var cancelledAt = new DateTime(2026, 3, 2, 12, 5, 0, DateTimeKind.Utc);
        int cancellationId;

        await using (var context = CreateContext())
        {
            var cancellation = new Booking
            {
                RoomId = room.Id,
                BookerName = "Cancelled",
                StartAt = new DateTime(2026, 3, 2, 9, 0, 0, DateTimeKind.Utc),
                EndAt = new DateTime(2026, 3, 2, 10, 0, 0, DateTimeKind.Utc),
                CancelledAt = cancelledAt,
            };
            context.Bookings.AddRange(
                cancellation,
                new Booking
                {
                    RoomId = room.Id,
                    BookerName = "Active",
                    StartAt = new DateTime(2026, 3, 2, 10, 0, 0, DateTimeKind.Utc),
                    EndAt = new DateTime(2026, 3, 2, 11, 0, 0, DateTimeKind.Utc),
                });
            await context.SaveChangesAsync();
            cancellationId = cancellation.Id;
        }

        await using var reader = CreateContext();
        var cancelled = await reader.Bookings.SingleAsync(booking => booking.BookerName == "Cancelled");
        var active = await reader.Bookings.SingleAsync(booking => booking.BookerName == "Active");

        Assert.NotNull(cancelled.CancelledAt);
        Assert.Equal(DateTimeKind.Utc, cancelled.CancelledAt.Value.Kind);
        Assert.Equal(cancelledAt, cancelled.CancelledAt.Value);
        Assert.Null(active.CancelledAt);

        var columns = await ReadStoredInstantColumnsAsync(reader, cancellationId);
        AssertStoredWithoutOffset(Assert.IsType<string>(columns.Cancelled), cancelledAt);
    }

    [Fact]
    public async Task Booking_referencing_an_unknown_room_is_rejected()
    {
        await using var context = CreateContext();
        context.Bookings.Add(new Booking
        {
            RoomId = 404,
            BookerName = "Nobody",
            StartAt = new DateTime(2026, 3, 2, 9, 0, 0, DateTimeKind.Utc),
            EndAt = new DateTime(2026, 3, 2, 10, 0, 0, DateTimeKind.Utc),
        });

        var error = await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());

        Assert.Contains("FOREIGN KEY", ConstraintError(error).Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Deleting_a_room_that_has_bookings_is_not_permitted()
    {
        var room = await AddRoomAsync("Room A");
        await AddBookingAsync(room.Id);

        await using var context = CreateContext();
        context.Rooms.Remove(await context.Rooms.SingleAsync(entity => entity.Id == room.Id));

        var error = await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());
        Assert.Contains("FOREIGN KEY", ConstraintError(error).Message, StringComparison.OrdinalIgnoreCase);

        await using var reader = CreateContext();
        Assert.Equal(1, await reader.Rooms.CountAsync());
        Assert.Equal(1, await reader.Bookings.CountAsync());
    }

    [Fact]
    public async Task Deleting_a_room_without_bookings_is_permitted()
    {
        var room = await AddRoomAsync("Room A");

        await using (var context = CreateContext())
        {
            context.Rooms.Remove(await context.Rooms.SingleAsync(entity => entity.Id == room.Id));
            await context.SaveChangesAsync();
        }

        await using var reader = CreateContext();
        Assert.Equal(0, await reader.Rooms.CountAsync());
    }

    [Fact]
    public void Foreign_key_enforcement_is_on_for_the_connection()
    {
        using var command = _connection.CreateCommand();
        command.CommandText = "PRAGMA foreign_keys;";

        Assert.Equal(1L, Convert.ToInt64(command.ExecuteScalar(), CultureInfo.InvariantCulture));
    }

    private BookingDbContext CreateContext()
    {
        return new BookingDbContext(_options);
    }

    private async Task<Room> AddRoomAsync(string name)
    {
        await using var context = CreateContext();
        var room = new Room { Name = name };
        context.Rooms.Add(room);
        await context.SaveChangesAsync();

        return room;
    }

    private async Task<Booking> AddBookingAsync(int roomId)
    {
        await using var context = CreateContext();
        var booking = new Booking
        {
            RoomId = roomId,
            BookerName = "Ada Lovelace",
            StartAt = new DateTime(2026, 3, 2, 9, 0, 0, DateTimeKind.Utc),
            EndAt = new DateTime(2026, 3, 2, 10, 0, 0, DateTimeKind.Utc),
        };
        context.Bookings.Add(booking);
        await context.SaveChangesAsync();

        return booking;
    }

    private static async Task<(string? Start, string? End, string? Cancelled)> ReadStoredInstantColumnsAsync(
        BookingDbContext context,
        int bookingId)
    {
        await using var command = context.Database.GetDbConnection().CreateCommand();
        command.CommandText = "SELECT StartAt, EndAt, CancelledAt FROM Bookings WHERE Id = $id;";
        command.Parameters.Add(new SqliteParameter("$id", bookingId));

        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());

        return (
            await reader.IsDBNullAsync(0) ? null : reader.GetString(0),
            await reader.IsDBNullAsync(1) ? null : reader.GetString(1),
            await reader.IsDBNullAsync(2) ? null : reader.GetString(2));
    }

    private static void AssertStoredWithoutOffset(string stored, DateTime expectedUtc)
    {
        // SQLite TEXT format is "yyyy-MM-dd HH:mm:ss[.fffffff]": no offset, no zone suffix.
        Assert.Matches(@"^\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}(\.\d{1,7})?$", stored);

        var parsed = DateTime.Parse(stored, CultureInfo.InvariantCulture, DateTimeStyles.None);
        Assert.Equal(expectedUtc, parsed);
    }

    private static SqliteException ConstraintError(DbUpdateException error)
    {
        return Assert.IsType<SqliteException>(error.InnerException);
    }
}
