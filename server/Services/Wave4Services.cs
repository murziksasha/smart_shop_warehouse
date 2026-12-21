using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using SoftForTorg.Server.Data;
using SoftForTorg.Server.Domain;
using SoftForTorg.Shared;

namespace SoftForTorg.Server.Services;

public class PeriodService(AppDbContext db, AuditService audit)
{
    public async Task<DateTime?> GetLastClosedToAsync()
    {
        var last = await db.ClosedPeriods.OrderByDescending(p => p.PeriodTo).FirstOrDefaultAsync();
        return last?.PeriodTo;
    }

    public async Task EnsureNotClosedAsync(DateTime documentDate)
    {
        var last = await GetLastClosedToAsync();
        if (last.HasValue && documentDate.Date <= last.Value.Date)
            throw new InvalidOperationException(
                $"Період до {last:dd.MM.yyyy} закрито. Зміни документів заборонені.");
    }

    public async Task<ClosedPeriod> CloseAsync(DateTime periodTo, Guid userId, string? comment)
    {
        var last = await GetLastClosedToAsync();
        var from = last?.Date.AddDays(1) ?? DateTime.UtcNow.Date.AddYears(-10);
        if (periodTo.Date < from)
            throw new InvalidOperationException("Дата закриття раніше вже закритого періоду.");

        var count = await db.Documents.CountAsync(d =>
            d.Status == DocumentStatus.Posted &&
            d.PostedAt != null &&
            d.PostedAt.Value.Date >= from &&
            d.PostedAt.Value.Date <= periodTo.Date);

        var period = new ClosedPeriod
        {
            PeriodFrom = from,
            PeriodTo = periodTo.Date,
            ClosedByUserId = userId,
            Comment = comment,
            DocumentsCount = count
        };
        db.ClosedPeriods.Add(period);

        db.Notifications.Add(new AppNotification
        {
            Kind = "info",
            Title = "Період закрито",
            Body = $"Закрито до {periodTo:dd.MM.yyyy}, документів: {count}",
            Link = "/settings"
        });

        await db.SaveChangesAsync();
        await audit.LogAsync(userId, "close_period", "ClosedPeriod", period.Id.ToString(),
            $"{from:yyyy-MM-dd}..{periodTo:yyyy-MM-dd}");
        return period;
    }

    public async Task<object> DeleteStatsAsync(DateTime before, Guid userId, bool keepBalances = true)
    {
        var last = await GetLastClosedToAsync();
        if (!last.HasValue || before.Date > last.Value.Date)
            throw new InvalidOperationException("Можна видаляти статистику лише всередині закритих періодів.");

        var cutoff = before.Date.AddDays(1);
        await using var tx = await db.Database.BeginTransactionAsync();
        try
        {
            var docs = await db.Documents
                .Include(d => d.Lines)
                .Where(d => d.PostedAt != null && d.PostedAt < cutoff)
                .ToListAsync();

            var docIds = docs.Select(d => d.Id).ToList();
            var movements = await db.StockMovements.Where(m => docIds.Contains(m.DocumentId)).ToListAsync();
            var fiscal = await db.FiscalReceipts.Where(f => docIds.Contains(f.DocumentId)).ToListAsync();

            db.StockMovements.RemoveRange(movements);
            db.FiscalReceipts.RemoveRange(fiscal);
            db.DocumentLines.RemoveRange(docs.SelectMany(d => d.Lines));
            db.Documents.RemoveRange(docs);

            // offline queue old
            var offline = await db.OfflineQueue.Where(o => o.CreatedAt < cutoff).ToListAsync();
            db.OfflineQueue.RemoveRange(offline);

            await db.SaveChangesAsync();
            await tx.CommitAsync();
            await audit.LogAsync(userId, "delete_stats", "ClosedPeriod", null,
                $"before={before:yyyy-MM-dd}; docs={docs.Count}; movements={movements.Count}");

            return new
            {
                deletedDocuments = docs.Count,
                deletedMovements = movements.Count,
                deletedFiscal = fiscal.Count,
                deletedAudit = 0,
                keepBalances
            };
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }

    public async Task<List<ClosedPeriod>> ListAsync() =>
        await db.ClosedPeriods.OrderByDescending(p => p.PeriodTo).Take(50).ToListAsync();
}

public class TemplateService(AppDbContext db)
{
    public async Task EnsureDefaultsAsync()
    {
        if (await db.PrintTemplates.AnyAsync()) return;

        db.PrintTemplates.AddRange(
            new PrintTemplate
            {
                Code = "receipt",
                Name = "Чек (за замовчуванням)",
                IsDefault = true,
                Body = """
                    {{company}}
                    НЕФІСКАЛЬНИЙ ЧЕК
                    --------------------------------
                    № {{number}}
                    {{date}}
                    Касир: {{cashier}}
                    --------------------------------
                    {{lines}}
                    --------------------------------
                    РАЗОМ: {{total}} грн
                    Готівка: {{paidCash}}
                    Картка: {{paidCard}}
                    {{footer}}
                    """
            },
            new PrintTemplate
            {
                Code = "label",
                Name = "Етикетка",
                IsDefault = true,
                Body = """
                    {{name}}
                    Арт: {{article}}
                    {{price}} грн
                    {{barcode}}
                    """
            },
            new PrintTemplate
            {
                Code = "invoice",
                Name = "Рахунок",
                IsDefault = true,
                Body = """
                    РАХУНОК {{number}}
                    Дата: {{date}}
                    Покупець: {{partner}}
                    --------------------------------
                    {{lines}}
                    --------------------------------
                    Разом: {{total}} грн
                    """
            },
            new PrintTemplate
            {
                Code = "price_tag",
                Name = "Цінник",
                IsDefault = true,
                Body = "{{name}}\n{{price}} грн\n{{barcode}}"
            }
        );
        await db.SaveChangesAsync();
    }

    public async Task<List<PrintTemplate>> ListAsync(string? code = null)
    {
        await EnsureDefaultsAsync();
        var q = db.PrintTemplates.Where(t => t.IsActive);
        if (!string.IsNullOrWhiteSpace(code))
            q = q.Where(t => t.Code == code);
        return await q.OrderBy(t => t.Code).ThenByDescending(t => t.IsDefault).ToListAsync();
    }

    public async Task<PrintTemplate> SaveAsync(PrintTemplate input)
    {
        if (input.Id == Guid.Empty || !await db.PrintTemplates.AnyAsync(t => t.Id == input.Id))
        {
            input.Id = input.Id == Guid.Empty ? Guid.NewGuid() : input.Id;
            input.UpdatedAt = DateTime.UtcNow;
            db.PrintTemplates.Add(input);
        }
        else
        {
            var t = await db.PrintTemplates.FindAsync(input.Id)!;
            t!.Name = input.Name;
            t.Body = input.Body;
            t.Code = input.Code;
            t.IsDefault = input.IsDefault;
            t.IsActive = input.IsActive;
            t.UpdatedAt = DateTime.UtcNow;
            if (input.IsDefault)
            {
                var others = await db.PrintTemplates.Where(x => x.Code == t.Code && x.Id != t.Id).ToListAsync();
                foreach (var o in others) o.IsDefault = false;
            }
        }
        await db.SaveChangesAsync();
        return input;
    }

    public static string Render(string template, Dictionary<string, string> data)
    {
        return Regex.Replace(template, @"\{\{(\w+)\}\}", m =>
        {
            var key = m.Groups[1].Value;
            return data.TryGetValue(key, out var v) ? v : "";
        });
    }

    public async Task<string> RenderReceiptAsync(Guid documentId, PrintService print)
    {
        await EnsureDefaultsAsync();
        var tpl = await db.PrintTemplates.FirstOrDefaultAsync(t => t.Code == "receipt" && t.IsDefault)
            ?? await db.PrintTemplates.FirstAsync(t => t.Code == "receipt");
        var model = await print.BuildReceiptAsync(documentId);
        var lines = string.Join("\n", model.Lines.Select(l =>
            $"{l.Name}\n  {l.Qty:0.###} x {l.Price:0.00} = {l.Amount:0.00}"));
        return Render(tpl.Body, new Dictionary<string, string>
        {
            ["company"] = model.CompanyName,
            ["number"] = model.DocumentNumber,
            ["date"] = model.Date.ToLocalTime().ToString("dd.MM.yyyy HH:mm"),
            ["cashier"] = model.Cashier,
            ["lines"] = lines,
            ["total"] = model.Total.ToString("0.00"),
            ["paidCash"] = model.PaidCash.ToString("0.00"),
            ["paidCard"] = model.PaidCard.ToString("0.00"),
            ["footer"] = model.Footer ?? ""
        });
    }
}

public class NotificationService(AppDbContext db, StockLimitService limits)
{
    public async Task<List<AppNotification>> ListAsync(int take = 50) =>
        await db.Notifications.OrderByDescending(n => n.CreatedAt).Take(take).ToListAsync();

    /// <summary>Wave 40: paged inbox.</summary>
    public async Task<object> PageAsync(bool? unreadOnly, string? kind, int skip, int take)
    {
        skip = Math.Max(0, skip);
        take = Math.Clamp(take, 1, 100);
        var q = db.Notifications.AsNoTracking().AsQueryable();
        if (unreadOnly == true) q = q.Where(n => !n.IsRead);
        if (!string.IsNullOrWhiteSpace(kind)) q = q.Where(n => n.Kind == kind);
        var total = await q.CountAsync();
        var unread = await db.Notifications.CountAsync(n => !n.IsRead);
        var items = await q.OrderByDescending(n => n.CreatedAt).Skip(skip).Take(take)
            .Select(n => new
            {
                n.Id,
                n.Kind,
                n.Title,
                n.Body,
                n.Link,
                n.IsRead,
                n.CreatedAt
            })
            .ToListAsync();
        return new { items, total, unread, skip, take };
    }

    public async Task MarkReadAsync(Guid id)
    {
        var n = await db.Notifications.FindAsync(id);
        if (n is null) return;
        n.IsRead = true;
        await db.SaveChangesAsync();
    }

    public async Task MarkAllReadAsync()
    {
        var list = await db.Notifications.Where(n => !n.IsRead).ToListAsync();
        foreach (var n in list) n.IsRead = true;
        await db.SaveChangesAsync();
    }

    public async Task<bool> DeleteAsync(Guid id)
    {
        var n = await db.Notifications.FindAsync(id);
        if (n is null) return false;
        db.Notifications.Remove(n);
        await db.SaveChangesAsync();
        return true;
    }

    public async Task RefreshLowStockAsync()
    {
        var low = await limits.LowStockAsync();
        if (low.Count == 0) return;
        // avoid spam: one per day
        var today = DateTime.UtcNow.Date;
        var exists = await db.Notifications.AnyAsync(n =>
            n.Kind == "low_stock" && n.CreatedAt >= today);
        if (exists) return;

        db.Notifications.Add(new AppNotification
        {
            Kind = "low_stock",
            Title = "Низькі залишки",
            Body = $"Позицій нижче мінімуму: {low.Count}. Створіть автозамовлення або замовлення постачальнику.",
            Link = "/stock-limits"
        });
        await db.SaveChangesAsync();
    }

    /// <summary>Хвиля 15: actionable alerts (agent offline, open shifts).</summary>
    public async Task RefreshActionableAsync(bool agentOnline)
    {
        var today = DateTime.UtcNow.Date;
        if (!agentOnline)
        {
            var exists = await db.Notifications.AnyAsync(n => n.Kind == "agent_offline" && n.CreatedAt >= today && !n.IsRead);
            if (!exists)
            {
                db.Notifications.Add(new AppNotification
                {
                    Kind = "agent_offline",
                    Title = "Hardware Agent offline",
                    Body = "Запустіть agent (порт 5088) для друку чеків і ваг.",
                    Link = "/settings"
                });
            }
        }

        var open = await db.CashShifts.CountAsync(s => s.IsOpen);
        if (open > 3)
        {
            var exists = await db.Notifications.AnyAsync(n => n.Kind == "many_shifts" && n.CreatedAt >= today && !n.IsRead);
            if (!exists)
            {
                db.Notifications.Add(new AppNotification
                {
                    Kind = "many_shifts",
                    Title = "Багато відкритих змін",
                    Body = $"Відкритих змін: {open}. Перевірте і закрийте зайві.",
                    Link = "/pos"
                });
            }
        }
        await db.SaveChangesAsync();
    }
}

public class InventoryOfflineService(AppDbContext db, DocumentService documents)
{
    public async Task<object> SyncAsync(string clientKey, Guid warehouseId, List<InventoryLineDto> lines, Guid userId)
    {
        var existing = await db.InventoryOfflineBatches.FirstOrDefaultAsync(b => b.ClientKey == clientKey);
        if (existing is not null)
            return new { existing.Id, existing.Status, existing.ResultDocumentId, existing.Error, dedup = true };

        var batch = new InventoryOfflineBatch
        {
            ClientKey = clientKey,
            WarehouseId = warehouseId,
            PayloadJson = JsonSerializer.Serialize(lines),
            Status = "pending"
        };
        db.InventoryOfflineBatches.Add(batch);
        await db.SaveChangesAsync();

        try
        {
            var req = new CreateDocumentRequest(
                DocumentType.Inventory,
                warehouseId,
                null, null, null, null,
                "Офлайн інвентаризація",
                lines.Select(l => new DocumentLineInput(l.ProductId, l.FactQty, 0, 0)).ToList(),
                PostImmediately: true
            );
            var doc = await documents.CreateAsync(req, userId);
            batch.Status = "posted";
            batch.ResultDocumentId = doc.Id;
            batch.ProcessedAt = DateTime.UtcNow;
        }
        catch (Exception ex)
        {
            batch.Status = "failed";
            batch.Error = ex.Message;
            batch.ProcessedAt = DateTime.UtcNow;
        }
        await db.SaveChangesAsync();
        return new { batch.Id, batch.Status, batch.ResultDocumentId, batch.Error, dedup = false };
    }

    public async Task<List<InventoryOfflineBatch>> ListAsync() =>
        await db.InventoryOfflineBatches.OrderByDescending(b => b.CreatedAt).Take(50).ToListAsync();
}

public record InventoryLineDto(Guid ProductId, decimal FactQty);

public class DashboardService(AppDbContext db, ReportService reports, StockLimitService limits)
{
    public async Task<object> SnapshotAsync()
    {
        var today = DateTime.UtcNow.Date;
        var yesterday = today.AddDays(-1);
        var salesToday = await db.Documents
            .Where(d => d.Type == DocumentType.Sale && d.Status == DocumentStatus.Posted
                        && d.PostedAt >= today)
            .ToListAsync();
        var salesYesterday = await db.Documents
            .Where(d => d.Type == DocumentType.Sale && d.Status == DocumentStatus.Posted
                        && d.PostedAt >= yesterday && d.PostedAt < today)
            .ToListAsync();
        var balances = await db.StockBalances.AsNoTracking().ToListAsync();
        var stockValue = balances.Sum(b => b.Quantity * b.AvgPurchasePrice);
        var sku = balances.Count(b => b.Quantity > 0);
        var low = await limits.LowStockAsync();
        var openShifts = await db.CashShifts.CountAsync(s => s.IsOpen);
        var unread = await db.Notifications.CountAsync(n => !n.IsRead);
        var abc = await reports.AbcAnalysisAsync(today.AddDays(-30), today);
        var byStore = await reports.SalesByStoreAsync(today, today);

        var todaySum = salesToday.Sum(s => s.TotalAmount);
        var ySum = salesYesterday.Sum(s => s.TotalAmount);
        var deltaPct = ySum > 0 ? Math.Round((todaySum - ySum) / ySum * 100m, 1) : (decimal?)null;

        return new
        {
            salesTodayCount = salesToday.Count,
            salesTodaySum = todaySum,
            salesYesterdayCount = salesYesterday.Count,
            salesYesterdaySum = ySum,
            salesDeltaPercent = deltaPct,
            stockValue,
            skuWithStock = sku,
            lowStockCount = low.Count,
            openShifts,
            unreadNotifications = unread,
            topA = abc.Where(a => a.Class == "A").Take(5),
            salesByStore = byStore
        };
    }
}
