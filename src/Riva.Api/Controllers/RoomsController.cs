using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Riva.Api.Contracts;
using Riva.Api.Data;

namespace Riva.Api.Controllers;

/// <summary>
/// Lists the bookable rooms. Ordering by identity is explicit so the schedule can render room sections in
/// a stable order instead of whatever the storage engine happens to return.
/// </summary>
[ApiController]
[Route("api/rooms")]
public sealed class RoomsController(BookingDbContext context) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<RoomResponse>>> GetRooms(CancellationToken cancellationToken)
    {
        var rooms = await context
            .Rooms
            .AsNoTracking()
            .OrderBy(room => room.Id)
            .Select(room => new RoomResponse(room.Id, room.Name))
            .ToListAsync(cancellationToken);

        return Ok(rooms);
    }
}
