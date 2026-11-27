using Microsoft.EntityFrameworkCore;
using Riva.Api.Models;

namespace Riva.Api.Data;

public sealed class BookingDbContext(DbContextOptions<BookingDbContext> options) : DbContext(options)
{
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
            booking.ToTable("Bookings");
            booking.HasKey(entity => entity.Id);
            booking.Property(entity => entity.BookerName).IsRequired().HasMaxLength(140);
            booking
                .HasOne(entity => entity.Room)
                .WithMany()
                .HasForeignKey(entity => entity.RoomId)
                .IsRequired()
                .OnDelete(DeleteBehavior.Restrict);
        });
    }
}
