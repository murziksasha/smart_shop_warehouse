using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SoftForTorg.Server.Data;
using SoftForTorg.Server.Domain;
using SoftForTorg.Shared;

namespace SoftForTorg.Server.Services;

// ─── Wave 15: held receipts ───

public class HeldReceiptService(AppDbContext db)
{
    public async Task<HeldReceipt> SaveAsync(Guid userId, string clientKey, string payloadJson, Guid? warehouseId, Guid? partnerId, string? label)
    {
        if (string.IsNullOrWhiteSpace(clientKey))
            clientKey = Guid.NewGuid().ToString("N");

        var existing = await db.HeldReceipts.FirstOrDefaultAsync(h => h.ClientKey == clientKey && h.UserId == userId);
        if (existing is not null)
        {
            existing.PayloadJson = payloadJson;
            existing.WarehouseId = warehouseId;
            existing.PartnerId = partnerId;
            existing.Label = label;
            existing.CreatedAt = DateTime.UtcNow;
            existing.ExpiresAt = DateTime.UtcNow.AddHours(24);
        }
        else
        {
            existing = new HeldReceipt
            {
                UserId = userId,
                ClientKey = clientKey,
                PayloadJson = payloadJson,
                WarehouseId = warehouseId,
                PartnerId = partnerId,
                Label = label,
                ExpiresAt = DateTime.UtcNow.AddHours(24)
            };
            db.HeldReceipts.Add(existing);
        }
        await db.SaveChangesAsync();
        return existing;
    }

    public async Task<List<object>> ListAsync(Guid userId) =>
        await db.HeldReceipts.AsNoTracking()
            .Where(h => h.UserId == userId && (h.ExpiresAt == null || h.ExpiresAt > DateTime.UtcNow))
            .OrderByDescending(h => h.CreatedAt)
            .Select(h => (object)new
            {
                h.Id,
                h.ClientKey,
                h.Label,
                h.WarehouseId,
                h.PartnerId,
                h.PayloadJson,
                h.CreatedAt,
                h.ExpiresAt
            })
            .ToListAsync();

    public async Task<object?> GetAsync(Guid id, Guid userId)
    {
        var h = await db.HeldReceipts.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == id && x.UserId == userId);
        return h is null ? null : new
        {
            h.Id,
            h.ClientKey,
            h.Label,
            h.WarehouseId,
            h.PartnerId,
            h.PayloadJson,
            h.CreatedAt
        };
    }

    public async Task DeleteAsync(Guid id, Guid userId)
    {
        var h = await db.HeldReceipts.FirstOrDefaultAsync(x => x.Id == id && x.UserId == userId);
        if (h is null) return;
        db.HeldReceipts.Remove(h);
        await db.SaveChangesAsync();
    }

    /// <summary>Wave 43: remove all held for user.</summary>
    public async Task<int> ClearAllAsync(Guid userId)
    {
        var list = await db.HeldReceipts.Where(h => h.UserId == userId).ToListAsync();
        if (list.Count == 0) return 0;
        db.HeldReceipts.RemoveRange(list);
        await db.SaveChangesAsync();
        return list.Count;
    }

    /// <summary>Wave 48: rename held receipt label.</summary>
    public async Task<object?> RenameAsync(Guid id, Guid userId, string? label)
    {
        var h = await db.HeldReceipts.FirstOrDefaultAsync(x => x.Id == id && x.UserId == userId);
        if (h is null) return null;
        if (string.IsNullOrWhiteSpace(label))
            h.Label = null;
        else
        {
            var t = label.Trim();
            h.Label = t.Length <= 80 ? t : t[..80];
        }
        await db.SaveChangesAsync();
        return new { h.Id, h.Label, h.ClientKey, h.CreatedAt };
    }
}

// ─── Wave 16: cash book + settlements + distribution ───

public class CashBookService(AppDbContext db, AuditService audit, PeriodService? periods = null)
{
    public async Task<CashBookEntry> AddAsync(Guid centerId, string kind, decimal amount, string description, Guid userId, Guid? docId = null)
    {
        if (periods is not null) await periods.EnsureNotClosedAsync(DateTime.UtcNow);
        kind = kind.ToLowerInvariant() switch
        {
            "out" or "expense" or "витрата" => "out",
            "collection" or "інкасація" or "inkas" => "collection",
            _ => "in"
        };
        if (amount <= 0) throw new InvalidOperationException("Сума має бути > 0");

        var e = new CashBookEntry
        {
            AccountingCenterId = centerId,
            Kind = kind,
            Amount = amount,
            Description = description?.Trim() ?? "",
            UserId = userId,
            RelatedDocumentId = docId,
            EntryDate = DateTime.UtcNow
        };
        db.CashBookEntries.Add(e);
        await db.SaveChangesAsync();
        await audit.LogAsync(userId, "cashbook", "CashBookEntry", e.Id.ToString(), $"{kind}:{amount}");
        return e;
    }

    public async Task<object> ListAsync(Guid? centerId, DateTime? from, DateTime? to)
    {
        var f = (from ?? DateTime.UtcNow.AddDays(-14)).Date;
        var t = (to ?? DateTime.UtcNow).Date.AddDays(1);
        var q = db.CashBookEntries.AsNoTracking().Where(e => e.EntryDate >= f && e.EntryDate < t);
        if (centerId is { } c) q = q.Where(e => e.AccountingCenterId == c);
        var rows = await q.OrderByDescending(e => e.EntryDate).Take(300).ToListAsync();
        var inn = rows.Where(r => r.Kind == "in").Sum(r => r.Amount);
        var outt = rows.Where(r => r.Kind is "out" or "collection").Sum(r => r.Amount);
        return new { from = f, to = t.AddDays(-1), totalIn = inn, totalOut = outt, balance = inn - outt, items = rows };
    }
}

public class SettlementService(AppDbContext db, AuditService audit, PeriodService? periods = null)
{
    public async Task<PartnerSettlement> CreateAsync(Guid partnerId, decimal amount, string kind, string? comment, Guid userId, Guid? docId = null)
    {
        if (periods is not null) await periods.EnsureNotClosedAsync(DateTime.UtcNow);
        if (amount <= 0) throw new InvalidOperationException("Сума > 0");
        kind = kind.Contains("supplier", StringComparison.OrdinalIgnoreCase) || kind == "to_supplier"
            ? "to_supplier"
            : "from_customer";

        var s = new PartnerSettlement
        {
            PartnerId = partnerId,
            Amount = amount,
            Kind = kind,
            Comment = comment,
            UserId = userId,
            RelatedDocumentId = docId
        };
        db.PartnerSettlements.Add(s);
        await db.SaveChangesAsync();
        await audit.LogAsync(userId, "settlement", "Partner", partnerId.ToString(), $"{kind}:{amount}");
        return s;
    }

    public async Task<List<object>> ListAsync(Guid? partnerId) =>
        await db.PartnerSettlements.AsNoTracking()
            .Include(s => s.Partner)
            .Where(s => partnerId == null || s.PartnerId == partnerId)
            .OrderByDescending(s => s.CreatedAt)
            .Take(200)
            .Select(s => (object)new
            {
                s.Id,
                s.PartnerId,
                partnerName = s.Partner != null ? s.Partner.Name : null,
                s.Amount,
                s.Kind,
                s.Comment,
                s.CreatedAt
            })
            .ToListAsync();
}

/// <summary>Розподіл з центрального складу на кілька точок (мульти-transfer).</summary>
public class DistributionService(DocumentService documents)
{
    public record DistLine(Guid ProductId, decimal Quantity, decimal? PurchasePrice);
    public record DistTarget(Guid WarehouseId, List<DistLine> Lines);

    public async Task<object> DistributeAsync(Guid sourceWarehouseId, List<DistTarget> targets, Guid userId, string? comment)
    {
        if (targets is null || targets.Count == 0)
            throw new InvalidOperationException("Вкажіть склади призначення");

        var created = new List<object>();
        foreach (var t in targets)
        {
            if (t.WarehouseId == sourceWarehouseId) continue;
            if (t.Lines is null || t.Lines.Count == 0) continue;

            var req = new CreateDocumentRequest(
                DocumentType.Transfer,
                sourceWarehouseId,
                null,
                null,
                null,
                t.WarehouseId,
                $"[Розподіл] {comment}".Trim(),
                t.Lines.Select(l => new DocumentLineInput(l.ProductId, l.Quantity, 0, l.PurchasePrice ?? 0)).ToList(),
                PostImmediately: true
            );
            var doc = await documents.CreateAsync(req, userId);
            created.Add(new { doc.Id, doc.Number, targetWarehouseId = t.WarehouseId });
        }
        return new { count = created.Count, documents = created };
    }
}

/// <summary>Серійники при продажу.</summary>
public class SaleSerialService(AppDbContext db, SerialService serials)
{
    public async Task ValidateAndMarkSoldAsync(Document sale)
    {
        if (sale.Type != DocumentType.Sale && sale.Type != DocumentType.CustomerReturn)
            return;

        foreach (var line in sale.Lines)
        {
            var product = line.Product ?? await db.Products.FindAsync(line.ProductId);
            if (product is null || !product.RequiresSerial) continue;

            var list = ParseSerials(line.SerialsJson);
            var need = (int)Math.Ceiling(line.Quantity);
            if (list.Count != need)
                throw new InvalidOperationException(
                    $"Товар «{product.Name}» вимагає {need} серійний(их) номер(ів), передано {list.Count}.");

            if (sale.Type == DocumentType.Sale)
            {
                foreach (var sn in list)
                    await serials.MarkSoldAsync(sn, sale.Id, sale.PartnerId);
            }
            else
            {
                // return: mark back in stock
                foreach (var snCode in list)
                {
                    var sn = await db.SerialNumbers.FirstOrDefaultAsync(s => s.Serial == snCode)
                        ?? throw new InvalidOperationException($"S/N {snCode} не знайдено");
                    sn.Status = SerialStatus.InStock;
                    sn.SoldAt = null;
                    sn.SaleDocumentId = null;
                }
                await db.SaveChangesAsync();
            }
        }
    }

    private static List<string> ParseSerials(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try
        {
            return JsonSerializer.Deserialize<List<string>>(json)?
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .Select(s => s.Trim())
                .ToList() ?? [];
        }
        catch
        {
            return json.Split(',', ';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        }
    }
}
