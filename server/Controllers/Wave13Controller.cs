using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SoftForTorg.Server.Auth;
using SoftForTorg.Server.Domain;
using SoftForTorg.Server.Services;
using SoftForTorg.Shared;

namespace SoftForTorg.Server.Controllers;

public record MedocExportRequest(List<Guid>? InvoiceIds, string StockForm = "F1");
public record StockFormRequest(string Form);
public record StationHeartbeatRequest(string Code, string? UserLogin, string? HostName);
public record ZplLabelsRequest(List<Guid> ProductIds, int Copies = 1, bool DownloadOnly = false);

[ApiController]
[Authorize]
[Route("api")]
public class Wave13Controller(
    MedocExportService medoc,
    CashierStationService stations,
    PrintService print,
    IHttpClientFactory http,
    ILogger<Wave13Controller> log) : ControllerBase
{
    private Guid UserId()
    {
        var id = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        return Guid.Parse(id!);
    }

    // ── МЕДОК package ──
    [HttpPost("tax/medoc-export")]
    [RequirePermission(Permissions.FinanceEdit, Permissions.SettingsManage)]
    public async Task<IActionResult> MedocExport([FromBody] MedocExportRequest? body)
    {
        var bytes = await medoc.BuildPackageAsync(body?.InvoiceIds, body?.StockForm ?? "F1", UserId());
        var name = $"medoc-pn-{DateTime.UtcNow:yyyyMMdd-HHmm}.zip";
        return File(bytes, "application/zip", name);
    }

    [HttpPost("tax/invoices/{id:guid}/stock-form")]
    [RequirePermission(Permissions.FinanceEdit)]
    public async Task<ActionResult> SetStockForm(Guid id, [FromBody] StockFormRequest body)
    {
        try { return Ok(await medoc.SetStockFormAsync(id, body.Form)); }
        catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
    }

    // ── Cashier stations ──
    [HttpGet("stations")]
    [RequirePermission(Permissions.SettingsManage, Permissions.NetworkManage)]
    public async Task<ActionResult> Stations() => Ok(await stations.ListAsync());

    [HttpPost("stations")]
    [RequirePermission(Permissions.SettingsManage)]
    public async Task<ActionResult> UpsertStation([FromBody] CashierStation input)
    {
        try { return Ok(await stations.UpsertAsync(input, UserId())); }
        catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
    }

    [HttpPost("stations/heartbeat")]
    public async Task<ActionResult> Heartbeat([FromBody] StationHeartbeatRequest body)
    {
        try { return Ok(await stations.HeartbeatAsync(body.Code, body.UserLogin, body.HostName)); }
        catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
    }

    [HttpDelete("stations/{id:guid}")]
    [RequirePermission(Permissions.SettingsManage)]
    public async Task<ActionResult> DisableStation(Guid id)
    {
        try
        {
            await stations.DeleteAsync(id, UserId());
            return Ok(new { ok = true });
        }
        catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
    }

    // ── ZPL labels ──
    [HttpPost("print/labels/zpl")]
    [RequirePermission(Permissions.ProductsView)]
    public async Task<ActionResult> LabelsZpl([FromBody] ZplLabelsRequest request)
    {
        var copies = Math.Clamp(request.Copies <= 0 ? 1 : request.Copies, 1, 20);
        var labels = await print.BuildLabelsAsync(request.ProductIds ?? []);
        var zplList = labels.Select(l => ZplLabelBuilder.Build(l.Name, l.Barcode, l.Price, l.Article, copies)).ToList();
        var combined = string.Join("\n", zplList);
        var payload = new { type = "zpl", texts = zplList, zpl = combined, labels, copies };

        if (request.DownloadOnly)
            return Ok(new { sentToAgent = false, agentStatus = "download", zpl = combined, count = zplList.Count, copies });

        var sent = false;
        var status = "not_sent";
        try
        {
            var client = http.CreateClient("agent");
            client.Timeout = TimeSpan.FromSeconds(4);
            var res = await client.PostAsJsonAsync(print.AgentUrl.TrimEnd('/') + "/print/zpl", payload);
            status = await res.Content.ReadAsStringAsync();
            sent = res.IsSuccessStatusCode;
        }
        catch (Exception ex)
        {
            log.LogWarning(ex, "ZPL agent offline");
            status = "agent_offline";
        }

        return Ok(new { sentToAgent = sent, agentStatus = status, zpl = combined, count = zplList.Count, copies });
    }
}
