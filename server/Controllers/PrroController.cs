using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SoftForTorg.Server.Data;
using SoftForTorg.Server.Domain;
using SoftForTorg.Server.Services;

namespace SoftForTorg.Server.Controllers;

[ApiController]
[Authorize]
[Route("api/prro")]
public class PrroController(PrroService prro, AppDbContext db) : ControllerBase
{
    [HttpGet("settings")]
    public async Task<ActionResult> GetSettings() => Ok(await prro.GetSettingsAsync());

    [HttpPut("settings")]
    public async Task<ActionResult> SaveSettings([FromBody] PrroSettings settings) =>
        Ok(await prro.SaveSettingsAsync(settings));

    [HttpGet("receipts")]
    public async Task<ActionResult> Receipts([FromQuery] int take = 50) =>
        Ok(await db.FiscalReceipts.OrderByDescending(r => r.CreatedAt).Take(take).ToListAsync());

    [HttpPost("fiscalize/{documentId:guid}")]
    public async Task<ActionResult> Fiscalize(Guid documentId, [FromQuery] bool isReturn = false)
    {
        var doc = await db.Documents.Include(d => d.Lines).ThenInclude(l => l.Product)
            .FirstOrDefaultAsync(d => d.Id == documentId);
        if (doc is null) return NotFound();
        var fr = await prro.TryFiscalizeAsync(doc, isReturn);
        await db.SaveChangesAsync();
        if (fr is null)
            return Ok(new { message = "пРРО вимкнено або auto-fiscalize off", fiscalStatus = doc.FiscalStatus });
        if (fr.Status == SoftForTorg.Shared.FiscalStatus.Failed)
            return BadRequest(new
            {
                message = fr.Error ?? "Фіскалізація не вдалася",
                fiscalStatus = fr.Status,
                receipt = fr
            });
        return Ok(fr);
    }
}
