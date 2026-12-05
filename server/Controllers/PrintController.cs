using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SoftForTorg.Server.Services;

namespace SoftForTorg.Server.Controllers;

public record PrintLabelsRequest(List<Guid> ProductIds);
public record AgentPrintResult(bool SentToAgent, string? AgentStatus, object Payload, string? Message = null);

[ApiController]
[Authorize]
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
        var labels = await print.BuildLabelsAsync(request.ProductIds ?? []);
        var texts = labels.Select(print.FormatLabelText).ToList();
        var payload = new { type = "labels", labels, texts };
        var sent = await TrySendAgentAsync("/print/labels", payload);
        return Ok(new { sentToAgent = sent.ok, agentStatus = sent.status, labels, texts });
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
