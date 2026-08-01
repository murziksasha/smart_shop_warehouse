using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SoftForTorg.Server.Data;
using SoftForTorg.Server.Domain;
using SoftForTorg.Shared;

namespace SoftForTorg.Server.Services;

/// <summary>Хвиля 17: звіт розбіжностей інвентаризації + перерахунок.</summary>
public class InventoryVarianceService(AppDbContext db, StockService stock, DocumentService documents, AuditService audit)
{
    public async Task<object> PreviewAsync(Guid warehouseId, bool onlyDiff = false)
    {
        var balances = await db.StockBalances.AsNoTracking()
            .Include(b => b.Product)
            .Where(b => b.WarehouseId == warehouseId)
            .OrderBy(b => b.Product!.Name)
            .ToListAsync();

        var lines = balances.Select(b =>
        {
            var book = b.Quantity;
            var avg = b.AvgPurchasePrice;
            return new
            {
                productId = b.ProductId,
                name = b.Product?.Name ?? "",
                article = b.Product?.Article,
                barcode = b.Product?.Barcode,
                bookQty = book,
                factQty = book,
                varianceQty = 0m,
                avgCost = avg,
                varianceValue = 0m
            };
        }).ToList();

        return new
        {
            warehouseId,
            generatedAt = DateTime.UtcNow,
            totalSkus = lines.Count,
            lines
        };
    }

    public async Task<object> ReportFromDocumentAsync(Guid documentId)
    {
        var doc = await db.Documents.AsNoTracking()
            .Include(d => d.Lines).ThenInclude(l => l.Product)
            .Include(d => d.Warehouse)
            .FirstOrDefaultAsync(d => d.Id == documentId)
            ?? throw new InvalidOperationException("Документ не знайдено.");

        if (doc.Type != DocumentType.Inventory)
            throw new InvalidOperationException("Звіт розбіжностей лише для інвентаризації.");

        var lines = doc.Lines.OrderBy(l => l.LineNo).Select(l =>
        {
            var book = l.BookQuantity ?? 0;
            var fact = l.Quantity;
            var varQty = fact - book;
            var cost = l.PurchasePrice;
            return new
            {
                productId = l.ProductId,
                name = l.Product?.Name ?? "",
                article = l.Product?.Article,
                barcode = l.Product?.Barcode,
                bookQty = book,
                factQty = fact,
                varianceQty = varQty,
                avgCost = cost,
                varianceValue = Math.Round(varQty * cost, 2, MidpointRounding.AwayFromZero)
            };
        }).ToList();

        var surplus = lines.Where(l => l.varianceQty > 0).ToList();
        var shortage = lines.Where(l => l.varianceQty < 0).ToList();
        var equal = lines.Count(l => l.varianceQty == 0);

        return new
        {
            documentId = doc.Id,
            number = doc.Number,
            status = doc.Status.ToString(),
            warehouseId = doc.WarehouseId,
            warehouseName = doc.Warehouse?.Name,
            postedAt = doc.PostedAt,
            comment = doc.Comment,
            totalSkus = lines.Count,
            equalCount = equal,
            surplusCount = surplus.Count,
            shortageCount = shortage.Count,
            surplusValue = surplus.Sum(l => l.varianceValue),
            shortageValue = shortage.Sum(l => l.varianceValue),
            netVarianceValue = lines.Sum(l => l.varianceValue),
            lines
        };
    }

    public async Task<object> LastReportAsync(Guid warehouseId)
    {
        var last = await db.Documents.AsNoTracking()
            .Where(d => d.WarehouseId == warehouseId && d.Type == DocumentType.Inventory && d.Status == DocumentStatus.Posted)
            .OrderByDescending(d => d.PostedAt)
            .Select(d => d.Id)
            .FirstOrDefaultAsync();
        if (last == Guid.Empty)
            return new { warehouseId, message = "Немає проведених інвентаризацій", lines = Array.Empty<object>() };
        return await ReportFromDocumentAsync(last);
    }

    /// <summary>Чернетка перерахунку: лише рядки з різницею (або всі).</summary>
    public async Task<DocumentDto> CreateRecountDraftAsync(
        Guid warehouseId,
        Guid userId,
        List<InventoryCountLine>? counts,
        bool onlyDiff,
        bool postImmediately,
        string? comment)
    {
        List<DocumentLineInput> lines;
        if (counts is { Count: > 0 })
        {
            lines = [];
            foreach (var c in counts)
            {
                var book = c.BookQty ?? await stock.GetQuantityAsync(warehouseId, c.ProductId);
                var avg = await stock.GetAvgCostAsync(warehouseId, c.ProductId);
                var fact = c.FactQty;
                if (onlyDiff && fact == book) continue;
                lines.Add(new DocumentLineInput(c.ProductId, fact, avg, avg, 0, null, book));
            }
        }
        else
        {
            var balances = await db.StockBalances.AsNoTracking()
                .Where(b => b.WarehouseId == warehouseId)
                .ToListAsync();
            lines = balances.Select(b =>
                new DocumentLineInput(b.ProductId, b.Quantity, b.AvgPurchasePrice, b.AvgPurchasePrice, 0, null, b.Quantity)
            ).ToList();
        }

        if (lines.Count == 0)
            throw new InvalidOperationException(onlyDiff
                ? "Немає розбіжностей для перерахунку."
                : "Немає товарів на складі.");

        var doc = await documents.CreateAsync(new CreateDocumentRequest(
            DocumentType.Inventory,
            warehouseId,
            null, null, null, null,
            comment ?? (onlyDiff ? "Перерахунок (лише розбіжності)" : "Інвентаризація"),
            lines,
            PostImmediately: postImmediately
        ), userId);

        await audit.LogAsync(userId, "inventory_recount", "Document", doc.Id.ToString(),
            $"lines={lines.Count};onlyDiff={onlyDiff};post={postImmediately}");
        return doc;
    }
}

public record InventoryCountLine(Guid ProductId, decimal FactQty, decimal? BookQty = null);

/// <summary>Хвиля 17: live Nova Poshta HTTP (InternetDocument + tracking).</summary>
public static class NovaPoshtaApi
{
    public const string BaseUrl = "https://api.novaposhta.ua/v2.0/json/";
}
