using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SoftForTorg.Server.Auth;
using SoftForTorg.Server.Data;
using SoftForTorg.Server.Services;
using SoftForTorg.Shared;

namespace SoftForTorg.Server.Controllers;

public record OpenShiftRequest(Guid AccountingCenterId, decimal OpeningCash);
public record CloseShiftRequest(decimal ClosingCash);

[ApiController]
[Authorize]
[RequirePermission(Permissions.PosUse)]
[Route("api/cash")]
public class CashController(CashShiftService shifts, ReportService reports, AppDbContext db) : ControllerBase
{
    [HttpGet("shift/open")]
    public async Task<ActionResult<CashShiftDto>> GetOpen([FromQuery] Guid accountingCenterId)
    {
        var shift = await shifts.GetOpenAsync(accountingCenterId);
        return shift is null ? NotFound(new { message = "Немає відкритої зміни" }) : Ok(shift);
    }

    /// <summary>Wave 42: list all open shifts (owner/admin dashboard).</summary>
    [HttpGet("shifts/open")]
    [RequirePermission(Permissions.PosUse, Permissions.ReportsView)]
    public async Task<ActionResult> ListOpenShifts()
    {
        var items = await db.CashShifts.AsNoTracking()
            .Where(s => s.IsOpen)
            .OrderByDescending(s => s.OpenedAt)
            .Select(s => new
            {
                s.Id,
                s.AccountingCenterId,
                centerName = s.AccountingCenter != null ? s.AccountingCenter.Name : null,
                s.OpenedAt,
                s.OpeningCash,
                s.OpenedByUserId,
                openedBy = s.OpenedByUser != null ? s.OpenedByUser.DisplayName : null
            })
            .ToListAsync();
        return Ok(items);
    }

    [HttpPost("shift/open")]
    public async Task<ActionResult<CashShiftDto>> Open([FromBody] OpenShiftRequest request)
    {
        if (!await User.CanAccessCenterAsync(db, GetUserId(), request.AccountingCenterId, Permissions.ReportsView))
            return Forbid();
        try
        {
            var shift = await shifts.OpenAsync(request.AccountingCenterId, GetUserId(), request.OpeningCash);
            return Ok(shift);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPost("shift/{id:guid}/close")]
    public async Task<ActionResult<CashShiftDto>> Close(Guid id, [FromBody] CloseShiftRequest request)
    {
        var existing = await db.CashShifts.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id);
        if (existing is null) return NotFound(new { message = "Зміну не знайдено" });
        if (!await User.CanMutateShiftAsync(db, GetUserId(), existing, Permissions.ReportsView))
            return Forbid();
        try
        {
            var shift = await shifts.CloseAsync(id, GetUserId(), request.ClosingCash);
            return Ok(shift);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpGet("shift/{id:guid}/report")]
    public async Task<ActionResult> ShiftReport(Guid id)
    {
        var existing = await db.CashShifts.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id);
        if (existing is null) return NotFound(new { message = "Зміну не знайдено" });
        if (!await User.CanAccessCenterAsync(db, GetUserId(), existing.AccountingCenterId, Permissions.ReportsView))
            return Forbid();
        try
        {
            return Ok(await reports.ShiftReportAsync(id));
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    private Guid GetUserId()
    {
        var id = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        return Guid.Parse(id!);
    }
}
