using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SoftForTorg.Server.Auth;
using SoftForTorg.Server.Services;
using SoftForTorg.Shared;

namespace SoftForTorg.Server.Controllers;

public record RestoreRequest(string FileName);

[ApiController]
[Authorize]
[RequirePermission(Permissions.BackupManage)]
[Route("api/backup")]
public class BackupController(BackupService backups) : ControllerBase
{
    [HttpGet]
    public ActionResult List() => Ok(backups.ListAll());

    [HttpPost]
    public async Task<ActionResult> Create()
    {
        try
        {
            return Ok(await backups.CreateAsync());
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    /// <summary>Wave 44: quick end-of-day backup (file prefix day-YYYYMMDD-…).</summary>
    [HttpPost("day")]
    public async Task<ActionResult> CreateDay()
    {
        try
        {
            return Ok(await backups.CreateDayAsync());
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpGet("verify/{fileName}")]
    public async Task<ActionResult> Verify(string fileName)
    {
        var (ok, message) = await backups.VerifyAsync(fileName);
        return Ok(new { ok, message, fileName });
    }

    [HttpPost("restore")]
    public async Task<ActionResult> Restore([FromBody] RestoreRequest request)
    {
        try
        {
            await backups.RestoreAsync(request.FileName);
            return Ok(new
            {
                message = "Базу відновлено. Перезапустіть сервер.",
                requireRestart = true,
                verified = true
            });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }
}
