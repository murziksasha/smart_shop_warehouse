using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SoftForTorg.Server.Auth;
using SoftForTorg.Server.Services;
using SoftForTorg.Shared;

namespace SoftForTorg.Server.Controllers;

/// <summary>Wave 44: sequences peek, day backup already on BackupController.</summary>
[ApiController]
[Authorize]
[Route("api")]
public class Wave44Controller(SequenceService sequences) : ControllerBase
{
    /// <summary>Document number counters (next preview, no increment).</summary>
    [HttpGet("sequences")]
    [RequirePermission(Permissions.SettingsManage, Permissions.DocumentsView, Permissions.ReportsView)]
    public async Task<ActionResult> Sequences()
        => Ok(new { items = await sequences.ListStatusAsync() });
}
