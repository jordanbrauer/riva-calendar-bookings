using Riva.Api.Controllers;
using Riva.Api.Data;
using Xunit;

namespace Riva.Api.Tests.Controllers;

/// <summary>
/// Pins the day window the listing filters on. The last representable day is the one case an HTTP round trip
/// cannot prove on every host: a bare <see cref="DateTime.MaxValue" /> carries
/// <see cref="DateTimeKind.Unspecified" />, so the UTC value converter rewrites it against the host zone and,
/// east of UTC, the window ends hours before the bookings that start late on <c>9999-12-31</c>. On a UTC host
/// that rewrite is a no-op, so the converted value looks identical either way; the bound's kind is what tells
/// the fixed clamp from the broken one, which is why these tests assert it directly.
/// </summary>
public sealed class BookingDayWindowTests
{
    [Fact]
    public void The_last_representable_day_ends_at_a_utc_instant()
    {
        var (start, endExclusive) = BookingsController.UtcDayWindow(DateOnly.MaxValue);

        Assert.Equal(DateTimeKind.Utc, start.Kind);
        Assert.Equal(new DateTime(9999, 12, 31, 0, 0, 0, DateTimeKind.Utc), start);

        // The kind is the assertion that catches the defect on any host: an unspecified bound is only
        // visibly wrong on hosts whose zone is not UTC. It pins the contract — the listing states its bound
        // as a UTC instant — so it stays correct even if the converter one day stopped treating an
        // unspecified value as local time; do not replace it with a value comparison.
        Assert.Equal(DateTimeKind.Utc, endExclusive.Kind);
        Assert.Equal(DateTime.MaxValue.Ticks, endExclusive.Ticks);
    }

    [Fact]
    public void The_last_representable_days_bound_survives_the_utc_converter_unchanged()
    {
        var (_, endExclusive) = BookingsController.UtcDayWindow(DateOnly.MaxValue);

        // The listing compares the stored string form of the bound, so the value the converter produces is
        // the value the window actually ends at. An unspecified bound is converted against the host zone
        // here, which is the rewrite this fix removes.
        var written = (DateTime)new UtcDateTimeConverter().ConvertToProvider(endExclusive)!;

        Assert.Equal(DateTime.MaxValue.Ticks, written.Ticks);
    }

    [Fact]
    public void The_last_representable_days_window_covers_an_instant_late_in_it()
    {
        var (start, endExclusive) = BookingsController.UtcDayWindow(DateOnly.MaxValue);
        var lateInTheDay = new DateTime(9999, 12, 31, 23, 0, 0, DateTimeKind.Utc);

        Assert.True(lateInTheDay >= start, "the window must start at midnight on its day");
        Assert.True(lateInTheDay < endExclusive, "the window must still hold an instant at 23:00 UTC");
    }

    [Fact]
    public void An_ordinary_day_ends_at_its_next_midnight_in_utc()
    {
        var (start, endExclusive) = BookingsController.UtcDayWindow(new DateOnly(2026, 3, 2));

        Assert.Equal(new DateTime(2026, 3, 2, 0, 0, 0, DateTimeKind.Utc), start);
        Assert.Equal(new DateTime(2026, 3, 3, 0, 0, 0, DateTimeKind.Utc), endExclusive);
        Assert.Equal(DateTimeKind.Utc, start.Kind);
        Assert.Equal(DateTimeKind.Utc, endExclusive.Kind);
    }

    [Fact]
    public void The_first_representable_day_is_an_ordinary_day()
    {
        // Both ends of DateOnly take the ordinary path: only the last day has no next midnight.
        var (start, endExclusive) = BookingsController.UtcDayWindow(DateOnly.MinValue);

        Assert.Equal(new DateTime(1, 1, 1, 0, 0, 0, DateTimeKind.Utc), start);
        Assert.Equal(new DateTime(1, 1, 2, 0, 0, 0, DateTimeKind.Utc), endExclusive);
        Assert.Equal(DateTimeKind.Utc, endExclusive.Kind);
    }
}
