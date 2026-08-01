using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SoftForTorg.Server.Services;

namespace SoftForTorg.Server.Controllers;

public record OpenShiftRequest(Guid AccountingCenterId, decimal OpeningCash);
public record CloseShiftRequest(decimal ClosingCash);

[ApiController]
[Authorize]
[Route("api/cash")]
public class CashController(CashShiftService shifts, ReportService reports) : ControllerBase
{
    [HttpGet("shift/open")]
    public async Task<ActionResult<CashShiftDto>> GetOpen([FromQuery] Guid accountingCenterId)
    {
        var shift = await shifts.GetOpenAsync(accountingCenterId);
        return shift is null ? NotFound(new { message = "Немає відкритої зміни" }) : Ok(shift);
    }

    [HttpPost("shift/open")]
    public async Task<ActionResult<CashShiftDto>> Open([FromBody] OpenShiftRequest request)
    {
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
