using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SoftForTorg.Server.Services;

namespace SoftForTorg.Server.Controllers;

[ApiController]
[Authorize]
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
}
