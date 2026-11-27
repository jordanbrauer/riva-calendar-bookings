namespace Riva.Api.Models;

/// <summary>
/// A bookable meeting room. The display name is unique so a room can be identified by name.
/// </summary>
public sealed class Room
{
    public int Id { get; set; }

    public string Name { get; set; } = string.Empty;
}
