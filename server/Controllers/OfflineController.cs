using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SoftForTorg.Server.Auth;
using SoftForTorg.Server.Services;
using SoftForTorg.Shared;

namespace SoftForTorg.Server.Controllers;

public record OfflineEnqueueRequest(string ClientKey, CreateDocumentRequest Document);

[ApiController]
[Authorize]
[Route("api/offline")]
public class OfflineController(OfflineQueueService queue) : ControllerBase
{
    [HttpPost("enqueue")]
    [RequirePermission(Permissions.PosUse)]
    public async Task<ActionResult> Enqueue([FromBody] OfflineEnqueueRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.ClientKey))
            return BadRequest(new { message = "ClientKey обов'язковий (ідемпотентність)" });

        var json = JsonSerializer.Serialize(request.Document);
        return Ok(await queue.EnqueueAsync(request.ClientKey, json));
    }

    [HttpPost("process")]
    [RequirePermission(Permissions.PosUse, Permissions.SettingsManage)]
    public async Task<ActionResult> Process([FromQuery] int take = 50)
    {
        // Wave 51: return counts for POS UI
        take = Math.Clamp(take, 1, 100);
        await queue.ProcessPendingAsync(take);
        return Ok(new { message = "ok", take });
    }

    [HttpGet("queue")]
    [RequirePermission(Permissions.SettingsManage, Permissions.PosUse)]
    public async Task<ActionResult> List() => Ok(await queue.ListAsync());
}
