using System.Globalization;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Riva.Api.Data;
using Riva.Api.Models;
using Xunit;

namespace Riva.Api.Tests.Data;

/// <summary>
/// Exercises the EF Core model through the migrated database the fixture creates, so every assertion runs
/// against the schema production uses rather than one <c>EnsureCreated</c> invented. The class shares that
/// database with its own tests, so each test creates a uniquely named room and asserts on the rows it wrote;
/// the three rooms the migration seeds are only ever read.
/// </summary>
public sealed class BookingDbContextTests : IClassFixture<RivaApiFixture>
{
    private static int _roomSequence;

    private readonly RivaApiFixture _database;

    public BookingDbContextTests(RivaApiFixture database)
    {
        _database = database;
    }

    [Fact]
    public async Task Room_persists_its_identity_and_display_name()
    {
        var names = new[] { NextRoomName(), NextRoomName() };

        await using (var context = CreateContext())
        {
            context.Rooms.AddRange(names.Select(name => new Room { Name = name }));
            await context.SaveChangesAsync();
        }

        await using var reader = CreateContext();
        var rooms = await reader
            .Rooms.Where(room => names.Contains(room.Name))
            .OrderBy(room => room.Id)
            .ToListAsync();

        Assert.Equal(names, rooms.Select(room => room.Name));
        Assert.All(rooms, room => Assert.True(room.Id > 0));
        Assert.NotEqual(rooms[0].Id, rooms[1].Id);
    }

    [Fact]
    public async Task Duplicate_room_name_is_rejected_by_the_unique_index()
    {
        var name = NextRoomName();

        await using (var context = CreateContext())
        {
            context.Rooms.Add(new Room { Name = name });
            await context.SaveChangesAsync();
        }

        await using var duplicate = CreateContext();
        duplicate.Rooms.Add(new Room { Name = name });

        var error = await Assert.ThrowsAsync<DbUpdateException>(() => duplicate.SaveChangesAsync());

        Assert.Contains("UNIQUE", ConstraintError(error).Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Booking_persists_every_field_and_its_room_reference()
    {
        var room = await AddRoomAsync();
        var startAt = new DateTime(2026, 3, 2, 9, 0, 0, DateTimeKind.Utc);
        var endAt = startAt.AddHours(1);
        var createdAt = new DateTime(2026, 3, 1, 16, 30, 15, DateTimeKind.Utc).AddTicks(1234567);
        var booking = new Booking
        {
            RoomId = room.Id,
            BookerName = "Ada Lovelace",
            StartAt = startAt,
            EndAt = endAt,
            CreatedAt = createdAt,
        };

        await using (var context = CreateContext())
        {
            context.Bookings.Add(booking);
            await context.SaveChangesAsync();
        }

        await using var reader = CreateContext();
        var stored = await reader.Bookings.Include(entity => entity.Room).SingleAsync(entity => entity.Id == booking.Id);

        Assert.Equal(room.Id, stored.RoomId);
        Assert.Equal(room.Name, stored.Room.Name);
        Assert.Equal("Ada Lovelace", stored.BookerName);
        Assert.Equal(startAt, stored.StartAt);
        Assert.Equal(DateTimeKind.Utc, stored.CreatedAt.Kind);
        Assert.Equal(endAt, stored.EndAt);
        Assert.Equal(createdAt, stored.CreatedAt);
        Assert.Null(stored.CancelledAt);
    }

    [Fact]
    public async Task Start_and_end_round_trip_as_utc_text_without_offsets()
    {
        var room = await AddRoomAsync();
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
        var stored = await reader.Bookings.SingleAsync(entity => entity.Id == booking.Id);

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
        var room = await AddRoomAsync();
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
        var stored = await reader.Bookings.SingleAsync(entity => entity.Id == booking.Id);

        Assert.Equal(DateTimeKind.Utc, stored.StartAt.Kind);
        Assert.Equal(localStart.ToUniversalTime(), stored.StartAt);
        Assert.Equal(localEnd.ToUniversalTime(), stored.EndAt);

        var columns = await ReadStoredInstantColumnsAsync(reader, booking.Id);
        AssertStoredWithoutOffset(Assert.IsType<string>(columns.Start), localStart.ToUniversalTime());
    }

    [Fact]
    public async Task Cancelled_at_round_trips_as_utc_and_stays_nullable()
    {
        var room = await AddRoomAsync();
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
        var cancelled = await reader.Bookings.SingleAsync(
            entity => entity.RoomId == room.Id && entity.CancelledAt != null);
        var active = await reader.Bookings.SingleAsync(
            entity => entity.RoomId == room.Id && entity.CancelledAt == null);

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
        var unknownRoomId = await context.Rooms.MaxAsync(room => room.Id) + 1;
        context.Bookings.Add(new Booking
        {
            RoomId = unknownRoomId,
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
        var room = await AddRoomAsync();
        await AddBookingAsync(room.Id);

        await using var context = CreateContext();
        context.Rooms.Remove(await context.Rooms.SingleAsync(entity => entity.Id == room.Id));

        var error = await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());
        Assert.Contains("FOREIGN KEY", ConstraintError(error).Message, StringComparison.OrdinalIgnoreCase);

        await using var reader = CreateContext();
        Assert.True(await reader.Rooms.AnyAsync(entity => entity.Id == room.Id));
        Assert.Equal(1, await reader.Bookings.CountAsync(entity => entity.RoomId == room.Id));
    }

    [Fact]
    public async Task Deleting_a_room_without_bookings_is_permitted()
    {
        var room = await AddRoomAsync();

        await using (var context = CreateContext())
        {
            context.Rooms.Remove(await context.Rooms.SingleAsync(entity => entity.Id == room.Id));
            await context.SaveChangesAsync();
        }

        await using var reader = CreateContext();
        Assert.False(await reader.Rooms.AnyAsync(entity => entity.Id == room.Id));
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
        // EF opens and closes the connection around its own queries; the raw read needs it open first.
        await context.Database.OpenConnectionAsync();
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
