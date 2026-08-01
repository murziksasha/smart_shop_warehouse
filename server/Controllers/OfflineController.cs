using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SoftForTorg.Server.Services;

namespace SoftForTorg.Server.Controllers;

public record OfflineEnqueueRequest(string ClientKey, CreateDocumentRequest Document);

[ApiController]
[Authorize]
[Route("api/offline")]
public class OfflineController(OfflineQueueService queue) : ControllerBase
{
    [HttpPost("enqueue")]
    public async Task<ActionResult> Enqueue([FromBody] OfflineEnqueueRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.ClientKey))
            return BadRequest(new { message = "ClientKey обов'язковий (ідемпотентність)" });

        var json = JsonSerializer.Serialize(request.Document);
        return Ok(await queue.EnqueueAsync(request.ClientKey, json));
    }

    [HttpPost("process")]
    public async Task<ActionResult> Process()
    {
        await queue.ProcessPendingAsync();
        return Ok(new { message = "ok" });
    }

    [HttpGet("queue")]
    public async Task<ActionResult> List() => Ok(await queue.ListAsync());
}
