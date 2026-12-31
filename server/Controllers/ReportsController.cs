using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SoftForTorg.Server.Auth;
using SoftForTorg.Server.Services;
using SoftForTorg.Shared;

namespace SoftForTorg.Server.Controllers;

[ApiController]
[Authorize]
[RequirePermission(Permissions.ReportsView, Permissions.PosUse)]
[Route("api/reports")]
public class ReportsController(ReportService reports) : ControllerBase
{
    [HttpGet("sales-by-day")]
    public async Task<ActionResult> SalesByDay([FromQuery] DateTime? from, [FromQuery] DateTime? to)
        => Ok(await reports.SalesByDayAsync(from, to));

    [HttpGet("sales-by-product")]
    public async Task<ActionResult> SalesByProduct([FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] int take = 50)
        => Ok(await reports.SalesByProductAsync(from, to, take));

    [HttpGet("shift/{shiftId:guid}")]
    public async Task<ActionResult> Shift(Guid shiftId)
    {
        try
        {
            return Ok(await reports.ShiftReportAsync(shiftId));
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpGet("abc")]
    public async Task<ActionResult> Abc([FromQuery] DateTime? from, [FromQuery] DateTime? to)
        => Ok(await reports.AbcAnalysisAsync(from, to));

    /// <summary>Wave 30: multi-store / multi-warehouse sales compare.</summary>
    [HttpGet("sales-by-store")]
    [RequirePermission(Permissions.ReportsView)]
    public async Task<ActionResult> SalesByStore([FromQuery] DateTime? from, [FromQuery] DateTime? to)
        => Ok(await reports.SalesByStoreAsync(from, to));

    /// <summary>Wave 42: hourly sales for today/period chart.</summary>
    [HttpGet("sales-by-hour")]
    public async Task<ActionResult> SalesByHour([FromQuery] DateTime? from, [FromQuery] DateTime? to)
        => Ok(await reports.SalesByHourAsync(from, to));
}
