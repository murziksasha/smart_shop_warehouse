using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SoftForTorg.Server.Auth;
using SoftForTorg.Server.Services;
using SoftForTorg.Shared;

namespace SoftForTorg.Server.Controllers;

public record PrintLabelsRequest(List<Guid> ProductIds, int Copies = 1);
public record AgentPrintResult(bool SentToAgent, string? AgentStatus, object Payload, string? Message = null);

[ApiController]
[Authorize]
[RequirePermission(Permissions.PosUse, Permissions.ProductsView, Permissions.DocumentsView)]
[Route("api/print")]
public class PrintController(PrintService print, IHttpClientFactory httpClientFactory, ILogger<PrintController> log) : ControllerBase
{
    [HttpGet("receipt/{documentId:guid}")]
    public async Task<ActionResult> ReceiptPreview(Guid documentId)
    {
        try
        {
            var model = await print.BuildReceiptAsync(documentId);
            var text = print.FormatReceiptText(model);
            return Ok(new { model, text, escPosBase64 = Convert.ToBase64String(print.ToEscPos(text)) });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPost("receipt/{documentId:guid}")]
    public async Task<ActionResult<AgentPrintResult>> ReceiptPrint(Guid documentId)
    {
        try
        {
            var model = await print.BuildReceiptAsync(documentId);
            var text = print.FormatReceiptText(model);
            var payload = new { type = "receipt", text, documentId, model };
            var sent = await TrySendAgentAsync("/print/receipt", payload);
            var message = sent.ok
                ? "Чек відправлено на принтер (agent)."
                : sent.status == "agent_offline"
                    ? "Agent offline — чек не надруковано. Запустіть agent і натисніть «Повторити друк»."
                    : $"Друк не вдався ({sent.status}). Повторіть друк з каси.";
            return Ok(new AgentPrintResult(sent.ok, sent.status, payload, message));
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPost("labels")]
    public async Task<ActionResult> Labels([FromBody] PrintLabelsRequest request)
    {
        var copies = Math.Clamp(request.Copies <= 0 ? 1 : request.Copies, 1, 20);
        var labels = await print.BuildLabelsAsync(request.ProductIds ?? []);
        var texts = labels.Select(print.FormatLabelText).ToList();
        // Wave 40: repeat texts per copy count for agent
        var expanded = new List<string>();
        foreach (var t in texts)
            for (var i = 0; i < copies; i++)
                expanded.Add(t);
        var payload = new { type = "labels", labels, texts = expanded, copies };
        var sent = await TrySendAgentAsync("/print/labels", payload);
        return Ok(new
        {
            sentToAgent = sent.ok,
            agentStatus = sent.status,
            labels,
            texts = expanded,
            copies,
            count = expanded.Count
        });
    }

    /// <summary>Wave 40: preview labels without sending to agent.</summary>
    [HttpPost("labels/preview")]
    public async Task<ActionResult> LabelsPreview([FromBody] PrintLabelsRequest request)
    {
        var copies = Math.Clamp(request.Copies <= 0 ? 1 : request.Copies, 1, 20);
        var ids = (request.ProductIds ?? []).Take(100).ToList();
        var labels = await print.BuildLabelsAsync(ids);
        var texts = labels.Select(print.FormatLabelText).ToList();
        return Ok(new
        {
            labels,
            texts,
            copies,
            count = labels.Count * copies,
            preview = string.Join("\n--------------------\n", texts.Take(12))
        });
    }

    private async Task<(bool ok, string status)> TrySendAgentAsync(string path, object payload)
    {
        try
        {
            var client = httpClientFactory.CreateClient("agent");
            client.Timeout = TimeSpan.FromSeconds(3);
            var res = await client.PostAsJsonAsync(print.AgentUrl.TrimEnd('/') + path, payload);
            var body = await res.Content.ReadAsStringAsync();
            return (res.IsSuccessStatusCode, body);
        }
        catch (Exception ex)
        {
            log.LogWarning(ex, "Hardware agent unavailable");
            return (false, "agent_offline");
        }
    }
}
