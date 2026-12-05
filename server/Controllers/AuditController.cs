using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SoftForTorg.Server.Auth;
using SoftForTorg.Server.Data;
using SoftForTorg.Shared;
using System.Text;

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
        take = Math.Clamp(take, 1, 500);
        var rows = await Query(null, null, null, null, null, null)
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

    /// <summary>Wave 33: paged + filtered audit journal.</summary>
    [HttpGet("page")]
    public async Task<ActionResult> Page(
        [FromQuery] string? q,
        [FromQuery] string? action,
        [FromQuery] string? entityType = null,
        [FromQuery] Guid? userId = null,
        [FromQuery] DateTime? from = null,
        [FromQuery] DateTime? to = null,
        [FromQuery] int skip = 0,
        [FromQuery] int take = 50)
    {
        skip = Math.Max(0, skip);
        take = Math.Clamp(take, 1, 100);
        var query = Query(q, action, from, to, entityType, userId);
        var total = await query.CountAsync();
        var items = await query
            .OrderByDescending(a => a.CreatedAt)
            .Skip(skip)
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
        return Ok(new { items, total, skip, take });
    }

    /// <summary>Wave 45: export respects entityType / from / to filters.</summary>
    [HttpGet("export")]
    public async Task<IActionResult> Export(
        [FromQuery] int take = 5000,
        [FromQuery] string? q = null,
        [FromQuery] string? action = null,
        [FromQuery] string? entityType = null,
        [FromQuery] Guid? userId = null,
        [FromQuery] DateTime? from = null,
        [FromQuery] DateTime? to = null)
    {
        take = Math.Clamp(take, 1, 20_000);
        var rows = await Query(q, action, from, to, entityType, userId)
            .OrderByDescending(a => a.CreatedAt)
            .Take(take)
            .ToListAsync();
        var sb = new StringBuilder();
        sb.AppendLine("createdAt;action;entityType;entityId;userId;details");
        foreach (var a in rows)
        {
            sb.Append(a.CreatedAt.ToString("o")).Append(';')
                .Append(Csv(a.Action)).Append(';')
                .Append(Csv(a.EntityType)).Append(';')
                .Append(Csv(a.EntityId)).Append(';')
                .Append(a.UserId).Append(';')
                .Append(Csv(a.Details)).AppendLine();
        }
        var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
        return File(bytes, "text/csv; charset=utf-8", $"audit-{DateTime.UtcNow:yyyyMMddHHmm}.csv");
    }

    IQueryable<Domain.AuditLog> Query(
        string? q, string? action, DateTime? from, DateTime? to,
        string? entityType, Guid? userId)
    {
        var query = db.AuditLogs.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(action))
            query = query.Where(a => a.Action == action);
        if (!string.IsNullOrWhiteSpace(entityType))
            query = query.Where(a => a.EntityType == entityType);
        if (userId.HasValue)
            query = query.Where(a => a.UserId == userId);
        if (from.HasValue)
            query = query.Where(a => a.CreatedAt >= from.Value.ToUniversalTime());
        if (to.HasValue)
            query = query.Where(a => a.CreatedAt < to.Value.ToUniversalTime().AddDays(1));
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            query = query.Where(a =>
                a.Action.Contains(term) ||
                (a.EntityType != null && a.EntityType.Contains(term)) ||
                (a.Details != null && a.Details.Contains(term)) ||
                (a.EntityId != null && a.EntityId.Contains(term)));
        }
        return query;
    }

    static string Csv(string? s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        if (s.Contains(';') || s.Contains('"') || s.Contains('\n'))
            return "\"" + s.Replace("\"", "\"\"") + "\"";
        return s;
    }
}
