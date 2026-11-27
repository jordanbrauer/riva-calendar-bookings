namespace Riva.Api.Models;

/// <summary>
/// A reservation of one room over one interval. Instants are UTC; cancellation keeps the row and
/// records when it happened so the slot becomes bookable again without losing what was booked.
/// </summary>
public sealed class Booking
{
    public int Id { get; set; }

    public int RoomId { get; set; }

    public Room Room { get; set; } = null!;

    public string BookerName { get; set; } = string.Empty;

    public DateTime StartAt { get; set; }

    public DateTime EndAt { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public DateTime? CancelledAt { get; set; }
}
