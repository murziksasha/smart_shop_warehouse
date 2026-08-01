using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SoftForTorg.Server.Services;

namespace SoftForTorg.Server.Controllers;

[ApiController]
[Authorize]
[Route("api/import-export")]
public class ImportExportController(ImportExportService ie) : ControllerBase
{
    [HttpGet("products.csv")]
    public async Task<IActionResult> ExportProducts()
    {
        var csv = await ie.ExportProductsCsvAsync();
        return File(Encoding.UTF8.GetBytes(csv), "text/csv; charset=utf-8", "products.csv");
    }

    [HttpGet("partners.csv")]
    public async Task<IActionResult> ExportPartners()
    {
        var csv = await ie.ExportPartnersCsvAsync();
        return File(Encoding.UTF8.GetBytes(csv), "text/csv; charset=utf-8", "partners.csv");
    }

    [HttpPost("products.csv")]
    public async Task<ActionResult> ImportProducts()
    {
        using var reader = new StreamReader(Request.Body, Encoding.UTF8);
        var csv = await reader.ReadToEndAsync();
        var (created, updated) = await ie.ImportProductsCsvAsync(csv, GetUserId());
        return Ok(new { created, updated });
    }

    [HttpPost("partners.csv")]
    public async Task<ActionResult> ImportPartners()
    {
        using var reader = new StreamReader(Request.Body, Encoding.UTF8);
        var csv = await reader.ReadToEndAsync();
        var (created, updated) = await ie.ImportPartnersCsvAsync(csv, GetUserId());
        return Ok(new { created, updated });
    }

    private Guid GetUserId()
    {
        var id = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        return Guid.Parse(id!);
    }
}
