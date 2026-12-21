using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SoftForTorg.Server.Auth;
using SoftForTorg.Server.Services;
using SoftForTorg.Shared;

namespace SoftForTorg.Server.Controllers;

/// <summary>Хвиля 17: інвентаризація (variance/recount), НП довідники.</summary>
[ApiController]
[Authorize]
[Route("api")]
public class Wave17Controller(
    InventoryVarianceService inventory,
    ShippingService shipping,
    MarketplaceService market,
    SequenceService sequences) : ControllerBase
{
    private Guid UserId()
    {
        var id = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        return Guid.Parse(id!);
    }

    // —— Inventory variance / recount ——

    [HttpGet("inventory/preview")]
    [RequirePermission(Permissions.DocumentsPost, Permissions.WarehouseView)]
    public async Task<ActionResult> InvPreview([FromQuery] Guid warehouseId, [FromQuery] bool onlyDiff = false) =>
        Ok(await inventory.PreviewAsync(warehouseId, onlyDiff));

    [HttpGet("inventory/report/{documentId:guid}")]
    [RequirePermission(Permissions.DocumentsView, Permissions.WarehouseView)]
    public async Task<ActionResult> InvReport(Guid documentId)
    {
        try { return Ok(await inventory.ReportFromDocumentAsync(documentId)); }
        catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
    }

    [HttpGet("inventory/last-report")]
    [RequirePermission(Permissions.DocumentsView, Permissions.WarehouseView)]
    public async Task<ActionResult> InvLast([FromQuery] Guid warehouseId) =>
        Ok(await inventory.LastReportAsync(warehouseId));

    [HttpPost("inventory/recount")]
    [RequirePermission(Permissions.DocumentsPost)]
    public async Task<ActionResult> InvRecount([FromBody] RecountIn input)
    {
        try
        {
            return Ok(await inventory.CreateRecountDraftAsync(
                input.WarehouseId,
                UserId(),
                input.Lines,
                input.OnlyDiff,
                input.PostImmediately,
                input.Comment));
        }
        catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
    }

    public record RecountIn(
        Guid WarehouseId,
        List<InventoryCountLine>? Lines,
        bool OnlyDiff = false,
        bool PostImmediately = false,
        string? Comment = null);

    // —— Nova Poshta helpers ——

    [HttpGet("shipments/np/cities")]
    [RequirePermission(Permissions.IntegrationsManage)]
    public async Task<ActionResult> NpCities([FromQuery] string? q) =>
        Ok(await shipping.SearchCitiesAsync(q ?? ""));

    [HttpGet("shipments/np/warehouses")]
    [RequirePermission(Permissions.IntegrationsManage)]
    public async Task<ActionResult> NpWarehouses([FromQuery] string cityRef, [FromQuery] string? q = null) =>
        Ok(await shipping.SearchWarehousesAsync(cityRef, q));

    // —— Marketplace polish ——

    [HttpPost("marketplace/orders/bulk-import")]
    [RequirePermission(Permissions.IntegrationsManage, Permissions.DocumentsPost)]
    public async Task<ActionResult> MpBulk([FromBody] BulkImportIn input)
    {
        try
        {
            return Ok(await market.BulkImportAsync(input.OrderIds, input.WarehouseId, UserId(), sequences));
        }
        catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
    }

    [HttpPatch("marketplace/orders/{id:guid}/status")]
    [RequirePermission(Permissions.IntegrationsManage, Permissions.DocumentsPost)]
    public async Task<ActionResult> MpStatus(Guid id, [FromBody] StatusIn input)
    {
        try { return Ok(await market.SetStatusAsync(id, input.Status)); }
        catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
    }

    public record BulkImportIn(Guid WarehouseId, List<Guid> OrderIds);
    public record StatusIn(string Status);
}
