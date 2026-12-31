using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SoftForTorg.Server.Auth;
using SoftForTorg.Server.Services;
using SoftForTorg.Shared;

namespace SoftForTorg.Server.Controllers;

[ApiController]
[Authorize]
[Route("api/telemetry")]
public class TelemetryController(TelemetryIngestService telemetry) : ControllerBase
{
    [HttpPost("events")]
    public async Task<ActionResult> Ingest([FromBody] TelemetryIngestRequest body)
    {
        var login = User.FindFirstValue(ClaimTypes.Name) ?? User.Identity?.Name;
        return Ok(await telemetry.IngestAsync(body, login));
    }

    [HttpGet("summary")]
    [RequirePermission(Permissions.SettingsManage)]
    public ActionResult Summary([FromQuery] int days = 3)
        => Ok(telemetry.Summary(days));
}
