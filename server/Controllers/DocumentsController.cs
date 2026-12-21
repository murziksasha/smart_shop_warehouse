using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SoftForTorg.Server.Auth;
using SoftForTorg.Server.Services;
using SoftForTorg.Shared;

namespace SoftForTorg.Server.Controllers;

public record ReturnFromSaleRequest(Guid? CashShiftId, List<DocumentLineInput>? Lines, string? Reason = null);
public record ShipInvoiceRequest(List<DocumentLineInput>? Lines);
public record PayInvoiceRequest(decimal PaidCash, decimal PaidCard);

[ApiController]
[Authorize]
[Route("api/documents")]
public class DocumentsController(DocumentService documents) : ControllerBase
{
    [HttpGet]
    [RequirePermission(Permissions.DocumentsView, Permissions.PosUse)]
    public async Task<ActionResult<List<DocumentDto>>> List([FromQuery] DocumentType? type, [FromQuery] int take = 100)
        => Ok(await documents.ListAsync(type, take));

    /// <summary>Wave 29: paged journal.</summary>
    [HttpGet("page")]
    [RequirePermission(Permissions.DocumentsView, Permissions.PosUse)]
    public async Task<ActionResult> Page(
        [FromQuery] DocumentType? type,
        [FromQuery] DocumentStatus? status,
        [FromQuery] string? q = null,
        [FromQuery] int skip = 0,
        [FromQuery] int take = 50)
        => Ok(await documents.ListPageAsync(type, status, skip, take, q));

    [HttpGet("{id:guid}")]
    [RequirePermission(Permissions.DocumentsView, Permissions.PosUse)]
    public async Task<ActionResult<DocumentDto>> Get(Guid id)
    {
        var doc = await documents.GetAsync(id);
        return doc is null ? NotFound() : Ok(doc);
    }

    [HttpPost]
    [RequirePermission(Permissions.DocumentsPost, Permissions.PosUse)]
    public async Task<ActionResult<DocumentDto>> Create([FromBody] CreateDocumentRequest request)
    {
        var canPostAny = User.HasPermission(Permissions.DocumentsPost);
        if (!canPostAny && request.Type is not (DocumentType.Sale or DocumentType.CustomerReturn))
            return Forbid();

        if (request.SkipFiscal && !canPostAny && !User.HasPermission(Permissions.SettingsManage))
            request = request with { SkipFiscal = false };

        try
        {
            return Ok(await documents.CreateAsync(request, GetUserId()));
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPost("{id:guid}/post")]
    [RequirePermission(Permissions.DocumentsPost, Permissions.PosUse)]
    public async Task<ActionResult<DocumentDto>> Post(Guid id)
    {
        if (!User.HasPermission(Permissions.DocumentsPost))
        {
            var existing = await documents.GetAsync(id);
            if (existing is null) return NotFound();
            if (existing.Type is not (DocumentType.Sale or DocumentType.CustomerReturn))
                return Forbid();
        }

        try
        {
            var doc = await documents.PostAsync(id, GetUserId());
            return Ok(doc);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPost("sales/{saleId:guid}/return")]
    [RequirePermission(Permissions.PosUse, Permissions.DocumentsPost)]
    public async Task<ActionResult<DocumentDto>> ReturnFromSale(Guid saleId, [FromBody] ReturnFromSaleRequest? body)
    {
        try
        {
            return Ok(await documents.CreateReturnFromSaleAsync(saleId, GetUserId(), body?.CashShiftId, body?.Lines, body?.Reason));
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPost("invoices/{id:guid}/reserve")]
    [RequirePermission(Permissions.DocumentsPost)]
    public async Task<ActionResult<DocumentDto>> ReserveInvoice(Guid id)
    {
        try { return Ok(await documents.ReserveInvoiceAsync(id, GetUserId())); }
        catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
    }

    [HttpPost("invoices/{id:guid}/ship")]
    [RequirePermission(Permissions.DocumentsPost)]
    public async Task<ActionResult<DocumentDto>> ShipInvoice(Guid id, [FromBody] ShipInvoiceRequest? body)
    {
        try { return Ok(await documents.ShipInvoiceAsync(id, GetUserId(), body?.Lines)); }
        catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
    }

    [HttpPost("invoices/{id:guid}/pay")]
    [RequirePermission(Permissions.DocumentsPost, Permissions.FinanceEdit)]
    public async Task<ActionResult<DocumentDto>> PayInvoice(Guid id, [FromBody] PayInvoiceRequest body)
    {
        try { return Ok(await documents.MarkInvoicePaidAsync(id, GetUserId(), body.PaidCash, body.PaidCard)); }
        catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
    }

    public record CancelRequest(string? Reason);

    [HttpPost("{id:guid}/cancel")]
    [RequirePermission(Permissions.DocumentsPost)]
    public async Task<ActionResult<DocumentDto>> Cancel(Guid id, [FromBody] CancelRequest? body)
    {
        try
        {
            var doc = await documents.CancelAsync(id, GetUserId(), body?.Reason);
            return Ok(doc);
        }
        catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
    }

    private Guid GetUserId()
    {
        var id = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        return Guid.Parse(id!);
    }
}
