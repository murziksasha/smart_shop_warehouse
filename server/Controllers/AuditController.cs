using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SoftForTorg.Server.Auth;
using SoftForTorg.Server.Data;
using SoftForTorg.Shared;

namespace SoftForTorg.Server.Controllers;

[ApiController]
[Authorize]
[RequirePermission(Permissions.SettingsManage, Permissions.UsersManage)]
[Route("api/audit")]
public class AuditController(AppDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult> List([FromQuery] int take = 100)
    {
        var rows = await db.AuditLogs
            .OrderByDescending(a => a.CreatedAt)
            .Take(take)
            .Select(a => new
            {
                a.Id,
                a.UserId,
                a.Action,
                a.EntityType,
                a.EntityId,
                a.Details,
                a.CreatedAt
            })
            .ToListAsync();
        return Ok(rows);
    }
}
