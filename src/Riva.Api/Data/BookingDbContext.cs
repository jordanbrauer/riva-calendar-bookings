using Microsoft.EntityFrameworkCore;
using Riva.Api.Models;

namespace Riva.Api.Data;

public sealed class BookingDbContext(DbContextOptions<BookingDbContext> options) : DbContext(options)
{
    /// <summary>
    /// Code points SQLite's <c>char()</c> needs spelled out to reproduce <c>char.IsWhiteSpace</c>: the
    /// Unicode White_Space property (U+0009-U+000D, U+0020, U+0085, U+00A0, U+1680, U+2000-U+200A,
    /// U+2028, U+2029, U+202F, U+205F, U+3000). SQLite has no whitespace predicate of its own.
    /// </summary>
    private const string WhitespaceCharacterCodes =
        "9, 10, 11, 12, 13, 32, 133, 160, 5760, 8192, 8193, 8194, 8195, 8196, 8197, 8198, 8199, 8200, "
        + "8201, 8202, 8232, 8233, 8239, 8287, 12288";

    public DbSet<Room> Rooms => Set<Room>();

    public DbSet<Booking> Bookings => Set<Booking>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // Applies to DateTime and DateTime? properties alike, so every instant persists as UTC.
        configurationBuilder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Room>(room =>
        {
            room.ToTable("Rooms");
            room.HasKey(entity => entity.Id);
            room.Property(entity => entity.Name).IsRequired();
            room.HasIndex(entity => entity.Name).IsUnique();
        });

        modelBuilder.Entity<Booking>(booking =>
        {
            // Invariants SQLite can express go in the schema so no code path can persist a row the
            // product rules forbid. Overlapping intervals cannot be expressed and stay in the API
            // layer (RIVA-7) and its concurrency handling (RIVA-8).
            booking.ToTable("Bookings", table =>
            {
                // Instants are fixed-width, offset-free UTC TEXT (see UtcDateTimeConverter), so the
                // lexical comparison SQLite performs is also the chronological one.
                table.HasCheckConstraint("CK_Bookings_EndAt_After_StartAt", "\"EndAt\" > \"StartAt\"");

                // SQLite's one-argument trim() only strips spaces, so the whole whitespace set is named
                // explicitly rather than relying on the default.
                table.HasCheckConstraint(
                    "CK_Bookings_BookerName_NotBlank",
                    $"length(trim(\"BookerName\", char({WhitespaceCharacterCodes}))) > 0");

                // Mirrors HasMaxLength(140) below, which SQLite does not enforce on its own.
                table.HasCheckConstraint(
                    "CK_Bookings_BookerName_MaxLength",
                    "length(\"BookerName\") <= 140");
            });

            booking.HasKey(entity => entity.Id);
            booking.Property(entity => entity.BookerName).IsRequired().HasMaxLength(140);
            booking
                .HasOne(entity => entity.Room)
                .WithMany()
                .HasForeignKey(entity => entity.RoomId)
                .IsRequired()
                .OnDelete(DeleteBehavior.Restrict);

            // A room cannot hold two active bookings that start at the same instant. The filter keeps
            // cancelled rows out, so cancelling releases the slot, and RoomId keeps rooms independent.
            booking
                .HasIndex(entity => new { entity.RoomId, entity.StartAt })
                .HasDatabaseName("IX_Bookings_RoomId_StartAt_Active")
                .IsUnique()
                .HasFilter("\"CancelledAt\" IS NULL");
        });
    }
}
