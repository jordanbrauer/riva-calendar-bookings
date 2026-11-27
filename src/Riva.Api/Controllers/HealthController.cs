using Microsoft.AspNetCore.Mvc;
using Riva.Api.Contracts;

namespace Riva.Api.Controllers;

/// <summary>
/// Answers liveness probes. It deliberately proves only that the process responds: no database is touched,
/// so a healthy answer never depends on storage being reachable.
/// </summary>
[ApiController]
[Route("api/health")]
public sealed class HealthController : ControllerBase
{
    /// <summary>Answers <c>{ "status": "ok" }</c> while the application is serving requests.</summary>
    [HttpGet]
    [ProducesResponseType<HealthResponse>(StatusCodes.Status200OK)]
    public ActionResult<HealthResponse> Get()
    {
        return Ok(new HealthResponse("ok"));
    }
}
