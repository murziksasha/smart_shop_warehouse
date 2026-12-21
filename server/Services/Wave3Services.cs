using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SoftForTorg.Server.Data;
using SoftForTorg.Server.Domain;
using SoftForTorg.Shared;

namespace SoftForTorg.Server.Services;

public class LocationService(AppDbContext db)
{
    public async Task<List<StorageLocation>> ListAsync(Guid? warehouseId)
    {
        var q = db.StorageLocations.Where(l => l.IsActive);
        if (warehouseId.HasValue) q = q.Where(l => l.WarehouseId == warehouseId);
        return await q.OrderBy(l => l.Code).ToListAsync();
    }

    public async Task<StorageLocation> CreateAsync(Guid warehouseId, string code, string? name)
    {
        var loc = new StorageLocation { WarehouseId = warehouseId, Code = code.Trim().ToUpperInvariant(), Name = name };
        db.StorageLocations.Add(loc);
        await db.SaveChangesAsync();
        return loc;
    }

    public async Task AssignAsync(Guid warehouseId, Guid productId, Guid locationId, decimal qty)
    {
        var pl = await db.ProductLocations.FirstOrDefaultAsync(x =>
            x.WarehouseId == warehouseId && x.ProductId == productId && x.StorageLocationId == locationId);
        if (pl is null)
        {
            pl = new ProductLocation { WarehouseId = warehouseId, ProductId = productId, StorageLocationId = locationId, Quantity = qty };
            db.ProductLocations.Add(pl);
        }
        else pl.Quantity = qty;
        await db.SaveChangesAsync();
    }

    public async Task<object> MapAsync(Guid warehouseId) =>
        await db.ProductLocations
            .Include(p => p.StorageLocation)
            .Where(p => p.WarehouseId == warehouseId)
            .Join(db.Products, pl => pl.ProductId, p => p.Id, (pl, p) => new
            {
                pl.ProductId,
                product = p.Name,
                location = pl.StorageLocation!.Code,
                locationName = pl.StorageLocation.Name,
                pl.Quantity
            }).ToListAsync();
}

public class SerialService(AppDbContext db)
{
    public async Task<SerialNumber> RegisterAsync(Guid productId, string serial, Guid? warehouseId, int warrantyMonths = 12)
    {
        if (await db.SerialNumbers.AnyAsync(s => s.Serial == serial))
            throw new InvalidOperationException("Серійний номер уже існує.");
        var sn = new SerialNumber
        {
            ProductId = productId,
            Serial = serial.Trim(),
            WarehouseId = warehouseId,
            WarrantyMonths = warrantyMonths,
            Status = SerialStatus.InStock
        };
        db.SerialNumbers.Add(sn);
        await db.SaveChangesAsync();
        return sn;
    }

    public async Task<SerialNumber?> FindAsync(string serial) =>
        await db.SerialNumbers.Include(s => s.Product).FirstOrDefaultAsync(s => s.Serial == serial);

    public async Task MarkSoldAsync(string serial, Guid saleDocId, Guid? partnerId)
    {
        var sn = await db.SerialNumbers.FirstOrDefaultAsync(s => s.Serial == serial)
            ?? throw new InvalidOperationException("S/N не знайдено.");
        if (sn.Status != SerialStatus.InStock)
            throw new InvalidOperationException("S/N не на складі.");
        sn.Status = SerialStatus.Sold;
        sn.SoldAt = DateTime.UtcNow;
        sn.WarrantyUntil = DateTime.UtcNow.AddMonths(sn.WarrantyMonths);
        sn.SaleDocumentId = saleDocId;
        sn.PartnerId = partnerId;
        await db.SaveChangesAsync();
    }

    public async Task<List<SerialNumber>> ListAsync(Guid? productId, SerialStatus? status)
    {
        var q = db.SerialNumbers.Include(s => s.Product).AsQueryable();
        if (productId.HasValue) q = q.Where(s => s.ProductId == productId);
        if (status.HasValue) q = q.Where(s => s.Status == status);
        return await q.OrderByDescending(s => s.CreatedAt).Take(200).ToListAsync();
    }
}

public class RepairService(AppDbContext db, StockService stock, PeriodService? periods = null, AuditService? audit = null)
{
    public async Task<RepairTicket> CreateAsync(RepairTicket ticket, Guid userId)
    {
        ticket.Number = await NextRepairNo();
        ticket.CreatedByUserId = userId;
        ticket.Status = RepairStatus.Accepted;
        if (ticket.SerialNumberId.HasValue)
        {
            var sn = await db.SerialNumbers.FindAsync(ticket.SerialNumberId.Value);
            if (sn is not null)
            {
                sn.Status = SerialStatus.InRepair;
                ticket.UnderWarranty = sn.WarrantyUntil.HasValue && sn.WarrantyUntil > DateTime.UtcNow;
            }
        }
        db.RepairTickets.Add(ticket);
        await db.SaveChangesAsync();
        return ticket;
    }

    public async Task<RepairTicket> UpdateStatusAsync(Guid id, RepairStatus status, string? diagnosis = null, string? work = null, decimal labor = 0)
    {
        var t = await db.RepairTickets.Include(r => r.Parts).FirstOrDefaultAsync(r => r.Id == id)
            ?? throw new InvalidOperationException("Заявку не знайдено.");
        t.Status = status;
        if (diagnosis is not null) t.Diagnosis = diagnosis;
        if (work is not null) t.WorkDone = work;
        if (labor > 0) t.LaborCost = labor;
        t.PartsCost = t.Parts.Sum(p => p.Quantity * p.UnitCost);
        t.TotalCost = t.UnderWarranty ? 0 : t.PartsCost + t.LaborCost;
        if (status == RepairStatus.Ready) t.ReadyAt = DateTime.UtcNow;
        if (status == RepairStatus.Issued)
        {
            t.IssuedAt = DateTime.UtcNow;
            if (t.SerialNumberId.HasValue)
            {
                var sn = await db.SerialNumbers.FindAsync(t.SerialNumberId.Value);
                if (sn is not null) sn.Status = SerialStatus.Sold;
            }
        }
        await db.SaveChangesAsync();
        return t;
    }

    public async Task AddPartAsync(Guid repairId, Guid productId, decimal qty, Guid warehouseId)
    {
        if (qty <= 0) throw new InvalidOperationException("Кількість запчастини має бути > 0.");
        if (periods is not null) await periods.EnsureNotClosedAsync(DateTime.UtcNow);

        var t = await db.RepairTickets.Include(r => r.Parts).FirstOrDefaultAsync(r => r.Id == repairId)
            ?? throw new InvalidOperationException("Немає заявки");

        await using var tx = await db.Database.BeginTransactionAsync();
        try
        {
            var cost = await stock.GetAvgCostAsync(warehouseId, productId);
            var docId = Guid.NewGuid();
            var lineId = Guid.NewGuid();
            var docNo = $"ЗЧ-{DateTime.UtcNow:yyyyMMddHHmmssff}";
            db.Documents.Add(new Document
            {
                Id = docId,
                Type = DocumentType.WriteOff,
                WarehouseId = warehouseId,
                Number = docNo,
                Status = DocumentStatus.Posted,
                PostedAt = DateTime.UtcNow,
                CreatedByUserId = t.CreatedByUserId,
                Comment = $"Запчастина до {t.Number}",
                TotalAmount = Math.Round(cost * qty, 2, MidpointRounding.AwayFromZero)
            });
            db.DocumentLines.Add(new DocumentLine
            {
                Id = lineId,
                DocumentId = docId,
                ProductId = productId,
                Quantity = qty,
                PurchasePrice = cost,
                Price = cost,
                Amount = Math.Round(cost * qty, 2, MidpointRounding.AwayFromZero),
                LineNo = 1
            });

            var prod = await db.Products.AsNoTracking().FirstOrDefaultAsync(p => p.Id == productId);
            if (prod is null || !prod.IsService)
            {
                var bal = await stock.GetOrCreateBalanceAsync(warehouseId, productId);
                var avail = bal.Quantity - bal.ReservedQuantity;
                if (avail < qty && !stock.AllowNegativeStock)
                    throw new InvalidOperationException("Недостатньо запчастин на складі.");
                bal.Quantity -= qty;
                if (!stock.AllowNegativeStock && bal.Quantity < 0) bal.Quantity = 0;
                bal.UpdatedAt = DateTime.UtcNow;
                db.StockMovements.Add(new StockMovement
                {
                    WarehouseId = warehouseId,
                    ProductId = productId,
                    DocumentId = docId,
                    DocumentLineId = lineId,
                    Kind = StockMovementKind.Out,
                    Quantity = qty,
                    UnitCost = cost,
                    OccurredAt = DateTime.UtcNow
                });
            }

            db.RepairParts.Add(new RepairPart { RepairTicketId = t.Id, ProductId = productId, Quantity = qty, UnitCost = cost });
            t.PartsCost += qty * cost;
            t.TotalCost = t.UnderWarranty ? 0 : t.PartsCost + t.LaborCost;
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            if (audit is not null)
                await audit.LogAsync(t.CreatedByUserId, "repair_part", "RepairTicket", t.Id.ToString(), $"{productId}:{qty}");
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }

    public async Task<List<RepairTicket>> ListAsync() =>
        await db.RepairTickets.Include(r => r.Partner).Include(r => r.Product)
            .OrderByDescending(r => r.CreatedAt).Take(100).ToListAsync();

    private async Task<string> NextRepairNo()
    {
        var c = await db.SequenceCounters.FirstOrDefaultAsync(x => x.Name == "repair");
        if (c is null) { c = new SequenceCounter { Name = "repair", Value = 0 }; db.SequenceCounters.Add(c); }
        c.Value++;
        await db.SaveChangesAsync();
        return $"СР-{c.Value:D6}";
    }
}

public class ProductionService(AppDbContext db, StockService stock, PeriodService? periods = null, AuditService? audit = null, SequenceService? sequences = null)
{
    public async Task<TechCard> SaveTechCardAsync(TechCard card, List<(Guid materialId, decimal qty)> lines)
    {
        if (card.Id == Guid.Empty || !await db.TechCards.AnyAsync(t => t.Id == card.Id))
        {
            card.Id = card.Id == Guid.Empty ? Guid.NewGuid() : card.Id;
            db.TechCards.Add(card);
        }
        else
        {
            db.TechCards.Update(card);
            var old = db.TechCardLines.Where(l => l.TechCardId == card.Id);
            db.TechCardLines.RemoveRange(old);
        }
        foreach (var (materialId, qty) in lines)
            db.TechCardLines.Add(new TechCardLine { TechCardId = card.Id, MaterialProductId = materialId, Quantity = qty });
        await db.SaveChangesAsync();
        return card;
    }

    public async Task<List<TechCard>> ListCardsAsync() =>
        await db.TechCards.Include(t => t.Product).Include(t => t.Lines).ThenInclude(l => l.MaterialProduct)
            .Where(t => t.IsActive).ToListAsync();

    public async Task<ProductionOrder> CreateOrderAsync(Guid techCardId, Guid warehouseId, decimal qty, Guid userId)
    {
        var card = await db.TechCards.Include(t => t.Lines).FirstOrDefaultAsync(t => t.Id == techCardId)
            ?? throw new InvalidOperationException("Техкарта не знайдена.");
        var c = await db.SequenceCounters.FirstOrDefaultAsync(x => x.Name == "prod.order");
        if (c is null) { c = new SequenceCounter { Name = "prod.order", Value = 0 }; db.SequenceCounters.Add(c); }
        c.Value++;
        var order = new ProductionOrder
        {
            Number = $"ВЗ-{c.Value:D6}",
            TechCardId = techCardId,
            WarehouseId = warehouseId,
            PlannedQty = qty,
            Status = ProductionOrderStatus.Planned,
            CreatedByUserId = userId
        };
        db.ProductionOrders.Add(order);
        await db.SaveChangesAsync();
        return order;
    }

    public async Task<ProductionOrder> ProduceAsync(Guid orderId, decimal qty)
    {
        if (periods is not null) await periods.EnsureNotClosedAsync(DateTime.UtcNow);
        var order = await db.ProductionOrders.Include(o => o.TechCard!).ThenInclude(t => t!.Lines)
            .FirstOrDefaultAsync(o => o.Id == orderId)
            ?? throw new InvalidOperationException("Замовлення не знайдено.");
        if (order.Status is ProductionOrderStatus.Cancelled or ProductionOrderStatus.Done)
            throw new InvalidOperationException("Замовлення вже завершено або скасовано.");
        if (qty <= 0) throw new InvalidOperationException("Кількість > 0");
        if (order.ProducedQty + qty > order.PlannedQty + 0.0001m)
            throw new InvalidOperationException("Випуск перевищує планову кількість замовлення.");

        var card = order.TechCard!;
        if (card.OutputQty <= 0)
            throw new InvalidOperationException("Вихід техкарти має бути > 0.");

        await using var tx = await db.Database.BeginTransactionAsync();
        try
        {
            decimal materialCost = 0;
            var docId = Guid.NewGuid();
            var docNumber = sequences is not null
                ? await sequences.NextDocumentNumberAsync(DocumentType.ProductionAct)
                : $"{order.Number}-{DateTime.UtcNow:HHmmssff}";
            var doc = new Document
            {
                Id = docId,
                Type = DocumentType.ProductionAct,
                Number = docNumber,
                WarehouseId = order.WarehouseId,
                Status = DocumentStatus.Posted,
                PostedAt = DateTime.UtcNow,
                CreatedByUserId = order.CreatedByUserId
            };
            db.Documents.Add(doc);

            foreach (var line in card.Lines)
            {
                var need = line.Quantity * qty / card.OutputQty;
                var bal = await stock.GetOrCreateBalanceAsync(order.WarehouseId, line.MaterialProductId);
                var avail = bal.Quantity - bal.ReservedQuantity;
                if (avail < need && !stock.AllowNegativeStock)
                    throw new InvalidOperationException($"Недостатньо матеріалу {line.MaterialProductId}");
                var cost = bal.AvgPurchasePrice;
                bal.Quantity -= need;
                if (!stock.AllowNegativeStock && bal.Quantity < 0) bal.Quantity = 0;
                bal.UpdatedAt = DateTime.UtcNow;
                materialCost += cost * need;
                db.StockMovements.Add(new StockMovement
                {
                    WarehouseId = order.WarehouseId,
                    ProductId = line.MaterialProductId,
                    DocumentId = docId,
                    Kind = StockMovementKind.Out,
                    Quantity = need,
                    UnitCost = cost,
                    OccurredAt = DateTime.UtcNow
                });
            }

            var unitCost = qty > 0 ? materialCost / qty : 0;
            db.DocumentLines.Add(new DocumentLine
            {
                DocumentId = docId,
                ProductId = card.ProductId,
                Quantity = qty,
                Price = Math.Round(unitCost, 2, MidpointRounding.AwayFromZero),
                PurchasePrice = unitCost,
                Amount = Math.Round(materialCost, 2, MidpointRounding.AwayFromZero),
                LineNo = 1
            });

            var finBal = await stock.GetOrCreateBalanceAsync(order.WarehouseId, card.ProductId);
            var oldQty = finBal.Quantity;
            var newQty = oldQty + qty;
            finBal.AvgPurchasePrice = newQty <= 0 ? unitCost
                : (oldQty <= 0 ? unitCost : ((finBal.AvgPurchasePrice * oldQty) + unitCost * qty) / newQty);
            finBal.Quantity = newQty;
            finBal.UpdatedAt = DateTime.UtcNow;
            db.StockMovements.Add(new StockMovement
            {
                WarehouseId = order.WarehouseId,
                ProductId = card.ProductId,
                DocumentId = docId,
                Kind = StockMovementKind.In,
                Quantity = qty,
                UnitCost = unitCost,
                OccurredAt = DateTime.UtcNow
            });

            order.ProducedQty += qty;
            order.MaterialCost += materialCost;
            order.Status = order.ProducedQty >= order.PlannedQty ? ProductionOrderStatus.Done : ProductionOrderStatus.InProgress;
            if (order.Status == ProductionOrderStatus.Done) order.CompletedAt = DateTime.UtcNow;
            doc.TotalAmount = Math.Round(materialCost, 2, MidpointRounding.AwayFromZero);
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            if (audit is not null)
                await audit.LogAsync(order.CreatedByUserId, "produce", "ProductionOrder", order.Id.ToString(), $"qty={qty};doc={docNumber}");
            return order;
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }

    public async Task<List<ProductionOrder>> ListOrdersAsync() =>
        await db.ProductionOrders.Include(o => o.TechCard).ThenInclude(t => t!.Product)
            .OrderByDescending(o => o.CreatedAt).Take(100).ToListAsync();
}

public class PayrollService(AppDbContext db)
{
    public async Task<PayrollPeriod> CalculateAsync(DateTime from, DateTime to)
    {
        var period = new PayrollPeriod { PeriodFrom = from, PeriodTo = to, Status = "open" };
        db.PayrollPeriods.Add(period);

        var users = await db.Users.Where(u => u.IsActive).ToListAsync();
        var defaultRule = await db.PayrollRules.FirstOrDefaultAsync(r => r.UserId == null && r.IsActive)
            ?? new PayrollRule { BaseSalary = 0, SalePercent = 2, ProfitPercent = 0 };

        var sales = await db.Documents.Include(d => d.Lines)
            .Where(d => d.Type == DocumentType.Sale && d.Status == DocumentStatus.Posted
                        && d.PostedAt >= from && d.PostedAt < to.AddDays(1))
            .ToListAsync();
        var returns = await db.Documents.Include(d => d.Lines)
            .Where(d => d.Type == DocumentType.CustomerReturn && d.Status == DocumentStatus.Posted
                        && d.PostedAt >= from && d.PostedAt < to.AddDays(1))
            .ToListAsync();

        foreach (var user in users)
        {
            var rule = await db.PayrollRules.FirstOrDefaultAsync(r => r.UserId == user.Id && r.IsActive) ?? defaultRule;
            var userSales = sales.Where(s => (s.PostedByUserId ?? s.CreatedByUserId) == user.Id).ToList();
            var userReturns = returns.Where(r => (r.PostedByUserId ?? r.CreatedByUserId) == user.Id).ToList();
            var salesAmt = userSales.Sum(s => s.TotalAmount) - userReturns.Sum(r => r.TotalAmount);
            var salesProfit = userSales.Sum(s => s.TotalAmount - s.Lines.Sum(l => l.PurchasePrice * l.Quantity));
            var retProfit = userReturns.Sum(r => r.TotalAmount - r.Lines.Sum(l => l.PurchasePrice * l.Quantity));
            var profit = salesProfit - retProfit;
            var bonus = Math.Round(salesAmt * rule.SalePercent / 100m + profit * rule.ProfitPercent / 100m, 2, MidpointRounding.AwayFromZero);
            period.Lines.Add(new PayrollLine
            {
                UserId = user.Id,
                SalesAmount = salesAmt,
                ProfitAmount = profit,
                BaseSalary = rule.BaseSalary,
                Bonus = bonus,
                Total = rule.BaseSalary + bonus
            });
        }
        await db.SaveChangesAsync();
        return await db.PayrollPeriods.Include(p => p.Lines).ThenInclude(l => l.User)
            .FirstAsync(p => p.Id == period.Id);
    }

    public async Task<List<PayrollPeriod>> ListAsync() =>
        await db.PayrollPeriods.Include(p => p.Lines).ThenInclude(l => l.User)
            .OrderByDescending(p => p.CreatedAt).Take(20).ToListAsync();

    public async Task<PayrollRule> SaveRuleAsync(PayrollRule rule)
    {
        if (rule.Id == Guid.Empty || !await db.PayrollRules.AnyAsync(r => r.Id == rule.Id))
        {
            rule.Id = Guid.NewGuid();
            db.PayrollRules.Add(rule);
        }
        else db.PayrollRules.Update(rule);
        await db.SaveChangesAsync();
        return rule;
    }
}

public class StockLimitService(AppDbContext db)
{
    public async Task<StockLimit> UpsertAsync(StockLimit limit)
    {
        var existing = await db.StockLimits.FirstOrDefaultAsync(l =>
            l.WarehouseId == limit.WarehouseId && l.ProductId == limit.ProductId);
        if (existing is null) db.StockLimits.Add(limit);
        else
        {
            existing.MinQty = limit.MinQty;
            existing.MaxQty = limit.MaxQty;
            existing.PreferredSupplierId = limit.PreferredSupplierId;
            limit = existing;
        }
        await db.SaveChangesAsync();
        return limit;
    }

    public async Task<List<object>> LowStockAsync(Guid? warehouseId = null)
    {
        var q = db.StockLimits.Include(l => l.Product).AsQueryable();
        if (warehouseId.HasValue) q = q.Where(l => l.WarehouseId == warehouseId);
        var limits = await q.ToListAsync();
        var result = new List<object>();
        foreach (var l in limits)
        {
            var bal = await db.StockBalances.FirstOrDefaultAsync(b =>
                b.WarehouseId == l.WarehouseId && b.ProductId == l.ProductId);
            var qty = bal?.Quantity ?? 0;
            if (qty <= l.MinQty)
            {
                var orderQty = Math.Max(l.MaxQty - qty, l.MinQty > 0 ? l.MinQty : 1);
                result.Add(new
                {
                    l.Id,
                    l.WarehouseId,
                    l.ProductId,
                    product = l.Product?.Name,
                    barcode = l.Product?.Barcode,
                    qty,
                    minQty = l.MinQty,
                    maxQty = l.MaxQty,
                    suggestedOrder = orderQty,
                    l.PreferredSupplierId,
                    isLow = true
                });
            }
        }
        return result;
    }

    public async Task<Document> CreateAutoOrderAsync(Guid warehouseId, Guid supplierId, Guid userId, SequenceService seq)
    {
        var limits = await db.StockLimits.Where(l => l.WarehouseId == warehouseId).ToListAsync();
        var orderLines = new List<(Guid productId, decimal qty)>();
        foreach (var l in limits)
        {
            var bal = await db.StockBalances.FirstOrDefaultAsync(b =>
                b.WarehouseId == l.WarehouseId && b.ProductId == l.ProductId);
            var qty = bal?.Quantity ?? 0;
            if (qty <= l.MinQty)
                orderLines.Add((l.ProductId, Math.Max(l.MaxQty - qty, l.MinQty)));
        }
        if (orderLines.Count == 0) throw new InvalidOperationException("Немає позицій нижче мінімуму.");

        var number = await seq.NextDocumentNumberAsync(DocumentType.StoreOrder);
        var doc = new Document
        {
            Type = DocumentType.StoreOrder,
            Number = number,
            WarehouseId = warehouseId,
            PartnerId = supplierId,
            Status = DocumentStatus.Draft,
            CreatedByUserId = userId,
            Comment = "Автозамовлення по мін. залишках"
        };
        var n = 1;
        foreach (var (productId, qty) in orderLines)
        {
            doc.Lines.Add(new DocumentLine
            {
                ProductId = productId,
                Quantity = qty,
                Price = 0,
                LineNo = n++
            });
        }
        db.Documents.Add(doc);
        await db.SaveChangesAsync();
        return doc;
    }
}

public class ShippingService(AppDbContext db, IHttpClientFactory httpFactory, ILogger<ShippingService> log, SecretProtector secrets)
{
    public async Task<IntegrationSettings> SettingsAsync()
    {
        var s = await db.IntegrationSettings.FirstOrDefaultAsync();
        if (s is null)
        {
            s = new IntegrationSettings { UseMockIntegrations = true };
            db.IntegrationSettings.Add(s);
            await db.SaveChangesAsync();
            return s;
        }
        return DecryptSettings(s);
    }

    public IntegrationSettings DecryptSettings(IntegrationSettings s) => new()
    {
        Id = s.Id,
        NovaPoshtaApiKey = secrets.Unprotect(s.NovaPoshtaApiKey) ?? s.NovaPoshtaApiKey,
        NovaPoshtaSenderCity = s.NovaPoshtaSenderCity,
        NovaPoshtaSenderWarehouse = s.NovaPoshtaSenderWarehouse,
        UkrPoshtaToken = secrets.Unprotect(s.UkrPoshtaToken) ?? s.UkrPoshtaToken,
        SmsProvider = s.SmsProvider,
        SmsApiKey = secrets.Unprotect(s.SmsApiKey) ?? s.SmsApiKey,
        PrivatToken = secrets.Unprotect(s.PrivatToken) ?? s.PrivatToken,
        MonobankToken = secrets.Unprotect(s.MonobankToken) ?? s.MonobankToken,
        UseMockIntegrations = s.UseMockIntegrations,
        EmailFrom = s.EmailFrom
    };

    public void ProtectInto(IntegrationSettings target, IntegrationSettings input)
    {
        if (!string.IsNullOrEmpty(input.NovaPoshtaApiKey) && !input.NovaPoshtaApiKey.All(c => c == '*'))
            target.NovaPoshtaApiKey = secrets.Protect(input.NovaPoshtaApiKey)!;
        if (!string.IsNullOrEmpty(input.UkrPoshtaToken) && !input.UkrPoshtaToken.All(c => c == '*'))
            target.UkrPoshtaToken = secrets.Protect(input.UkrPoshtaToken)!;
        if (!string.IsNullOrEmpty(input.SmsApiKey) && !input.SmsApiKey.All(c => c == '*'))
            target.SmsApiKey = secrets.Protect(input.SmsApiKey)!;
        if (!string.IsNullOrEmpty(input.PrivatToken) && !input.PrivatToken.All(c => c == '*'))
            target.PrivatToken = secrets.Protect(input.PrivatToken)!;
        if (!string.IsNullOrEmpty(input.MonobankToken) && !input.MonobankToken.All(c => c == '*'))
            target.MonobankToken = secrets.Protect(input.MonobankToken)!;
        target.NovaPoshtaSenderCity = input.NovaPoshtaSenderCity;
        target.NovaPoshtaSenderWarehouse = input.NovaPoshtaSenderWarehouse;
        target.UseMockIntegrations = input.UseMockIntegrations;
        target.EmailFrom = input.EmailFrom;
    }

    public async Task<Shipment> CreateTtnAsync(Shipment input)
    {
        var settings = await SettingsAsync();
        var c = await db.SequenceCounters.FirstOrDefaultAsync(x => x.Name == "shipment");
        if (c is null) { c = new SequenceCounter { Name = "shipment", Value = 0 }; db.SequenceCounters.Add(c); }
        c.Value++;
        input.Number = $"ВІД-{c.Value:D6}";

        var useLiveNp = input.Carrier == ShipmentCarrier.NovaPoshta
                        && !settings.UseMockIntegrations
                        && !string.IsNullOrWhiteSpace(settings.NovaPoshtaApiKey);

        if (useLiveNp)
        {
            await CreateNovaPoshtaLiveAsync(input, settings);
        }
        else
        {
            input.Ttn = input.Carrier switch
            {
                ShipmentCarrier.NovaPoshta => $"2045{Random.Shared.NextInt64(10000000000, 99999999999)}",
                ShipmentCarrier.UkrPoshta => $"050{Random.Shared.Next(100000000, 999999999)}",
                _ => $"TTN{c.Value:D10}"
            };
            input.Status = "created";
            input.ProviderResponse = JsonSerializer.Serialize(new
            {
                mode = "mock",
                carrier = input.Carrier.ToString(),
                ttn = input.Ttn,
                reason = settings.UseMockIntegrations ? "UseMockIntegrations=true"
                    : string.IsNullOrWhiteSpace(settings.NovaPoshtaApiKey) ? "no API key" : "carrier not live",
                trackingUrl = input.Carrier == ShipmentCarrier.NovaPoshta
                    ? $"https://novaposhta.ua/tracking/?cargo_number={input.Ttn}"
                    : $"https://track.ukrposhta.ua/tracking_UA.html?barcode={input.Ttn}"
            });
        }

        db.Shipments.Add(input);
        await db.SaveChangesAsync();
        return input;
    }

    private async Task CreateNovaPoshtaLiveAsync(Shipment input, IntegrationSettings settings)
    {
        try
        {
            // 1) Sender counterparty + contact + address
            var senders = await NpCallAsync(settings.NovaPoshtaApiKey, "Counterparty", "getCounterparties",
                new { CounterpartyProperty = "Sender", Page = "1" });
            var senderData = senders.GetProperty("data");
            if (senderData.GetArrayLength() == 0)
                throw new InvalidOperationException("НП: немає відправника в кабінеті. Створіть контрагента-відправника.");

            var sender = senderData[0];
            var senderRef = sender.GetProperty("Ref").GetString()!;
            var senderCity = !string.IsNullOrWhiteSpace(settings.NovaPoshtaSenderCity)
                ? settings.NovaPoshtaSenderCity!
                : sender.TryGetProperty("City", out var sc) ? sc.GetString() ?? "" : "";

            var contacts = await NpCallAsync(settings.NovaPoshtaApiKey, "Counterparty", "getCounterpartyContactPersons",
                new { Ref = senderRef, Page = "1" });
            var contactData = contacts.GetProperty("data");
            if (contactData.GetArrayLength() == 0)
                throw new InvalidOperationException("НП: немає контактної особи відправника.");
            var contactSender = contactData[0].GetProperty("Ref").GetString()!;
            var senderPhone = contactData[0].TryGetProperty("Phones", out var ph)
                ? ph.GetString() ?? ""
                : "";

            var addresses = await NpCallAsync(settings.NovaPoshtaApiKey, "Counterparty", "getCounterpartyAddresses",
                new { Ref = senderRef, CounterpartyProperty = "Sender" });
            var addrData = addresses.GetProperty("data");
            string senderAddressRef;
            if (!string.IsNullOrWhiteSpace(settings.NovaPoshtaSenderWarehouse))
                senderAddressRef = settings.NovaPoshtaSenderWarehouse!;
            else if (addrData.GetArrayLength() > 0)
                senderAddressRef = addrData[0].GetProperty("Ref").GetString()!;
            else
                throw new InvalidOperationException("НП: вкажіть NovaPoshtaSenderWarehouse (Ref відділення) у налаштуваннях.");

            if (string.IsNullOrWhiteSpace(senderCity) && addrData.GetArrayLength() > 0
                && addrData[0].TryGetProperty("CityRef", out var cr))
                senderCity = cr.GetString() ?? "";

            // 2) Recipient city
            var cityName = string.IsNullOrWhiteSpace(input.City) ? "Київ" : input.City!;
            var cities = await NpCallAsync(settings.NovaPoshtaApiKey, "Address", "searchSettlements",
                new { CityName = cityName, Limit = "5", Page = "1" });
            string cityRecipient;
            if (cities.GetProperty("data").GetArrayLength() > 0
                && cities.GetProperty("data")[0].TryGetProperty("Addresses", out var addrs)
                && addrs.GetArrayLength() > 0)
            {
                cityRecipient = addrs[0].TryGetProperty("DeliveryCity", out var dc)
                    ? dc.GetString()!
                    : addrs[0].GetProperty("Ref").GetString()!;
            }
            else
            {
                var cities2 = await NpCallAsync(settings.NovaPoshtaApiKey, "Address", "getCities",
                    new { FindByString = cityName, Limit = "5" });
                if (cities2.GetProperty("data").GetArrayLength() == 0)
                    throw new InvalidOperationException($"НП: місто «{cityName}» не знайдено.");
                cityRecipient = cities2.GetProperty("data")[0].GetProperty("Ref").GetString()!;
            }

            // 3) Recipient warehouse
            string recipientAddress;
            if (!string.IsNullOrWhiteSpace(input.WarehouseRef) && Guid.TryParse(input.WarehouseRef, out _))
            {
                recipientAddress = input.WarehouseRef!;
            }
            else
            {
                var whs = await NpCallAsync(settings.NovaPoshtaApiKey, "Address", "getWarehouses",
                    new { CityRef = cityRecipient, Limit = "20", Page = "1", FindByString = input.WarehouseRef ?? "" });
                if (whs.GetProperty("data").GetArrayLength() == 0)
                    throw new InvalidOperationException("НП: відділення отримувача не знайдено. Вкажіть WarehouseRef (Ref).");
                recipientAddress = whs.GetProperty("data")[0].GetProperty("Ref").GetString()!;
            }

            // 4) Create recipient counterparty (PrivatePerson)
            var phone = NormalizeUaPhone(input.RecipientPhone ?? "");
            var nameParts = (input.RecipientName ?? "Отримувач").Trim().Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
            var lastName = nameParts.Length > 0 ? nameParts[0] : "Отримувач";
            var firstName = nameParts.Length > 1 ? nameParts[1] : "Клієнт";

            var recipient = await NpCallAsync(settings.NovaPoshtaApiKey, "Counterparty", "save", new
            {
                FirstName = firstName,
                LastName = lastName,
                Phone = phone,
                CounterpartyType = "PrivatePerson",
                CounterpartyProperty = "Recipient"
            });
            if (recipient.GetProperty("data").GetArrayLength() == 0)
                throw new InvalidOperationException("НП: не вдалося створити отримувача.");
            var rec = recipient.GetProperty("data")[0];
            var recipientRef = rec.GetProperty("Ref").GetString()!;
            var contactRecipient = rec.TryGetProperty("ContactPerson", out var cp) && cp.ValueKind == JsonValueKind.Object
                ? cp.GetProperty("data")[0].GetProperty("Ref").GetString()!
                : rec.GetProperty("Ref").GetString()!;
            if (rec.TryGetProperty("ContactPerson", out var cp2)
                && cp2.ValueKind == JsonValueKind.Object
                && cp2.TryGetProperty("data", out var cpd)
                && cpd.GetArrayLength() > 0)
                contactRecipient = cpd[0].GetProperty("Ref").GetString()!;

            var weight = input.WeightKg <= 0 ? 1 : input.WeightKg;
            var cost = input.DeclaredValue <= 0 ? 100 : input.DeclaredValue;

            var doc = await NpCallAsync(settings.NovaPoshtaApiKey, "InternetDocument", "save", new Dictionary<string, string>
            {
                ["PayerType"] = "Sender",
                ["PaymentMethod"] = "Cash",
                ["DateTime"] = DateTime.Now.ToString("dd.MM.yyyy"),
                ["CargoType"] = "Cargo",
                ["VolumeGeneral"] = "0.1",
                ["Weight"] = weight.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture),
                ["ServiceType"] = "WarehouseWarehouse",
                ["SeatsAmount"] = "1",
                ["Description"] = "Товар SoftForTorg",
                ["Cost"] = cost.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture),
                ["CitySender"] = senderCity,
                ["Sender"] = senderRef,
                ["SenderAddress"] = senderAddressRef,
                ["ContactSender"] = contactSender,
                ["SendersPhone"] = NormalizeUaPhone(senderPhone),
                ["CityRecipient"] = cityRecipient,
                ["Recipient"] = recipientRef,
                ["RecipientAddress"] = recipientAddress,
                ["ContactRecipient"] = contactRecipient,
                ["RecipientsPhone"] = phone
            });

            var data = doc.GetProperty("data");
            if (data.GetArrayLength() == 0)
                throw new InvalidOperationException("НП: порожня відповідь InternetDocument/save.");

            var row = data[0];
            input.Ttn = row.TryGetProperty("IntDocNumber", out var ttnEl)
                ? ttnEl.GetString()
                : row.GetProperty("Ref").GetString();
            input.Status = "created";
            input.ProviderResponse = JsonSerializer.Serialize(new
            {
                mode = "live",
                carrier = "NovaPoshta",
                ttn = input.Ttn,
                refId = row.TryGetProperty("Ref", out var r) ? r.GetString() : null,
                costOnSite = row.TryGetProperty("CostOnSite", out var cos) ? cos.ToString() : null,
                estimatedDelivery = row.TryGetProperty("EstimatedDeliveryDate", out var ed) ? ed.GetString() : null,
                trackingUrl = $"https://novaposhta.ua/tracking/?cargo_number={input.Ttn}"
            });
            log.LogInformation("NP TTN created live: {Ttn}", input.Ttn);
        }
        catch (Exception ex) when (ex is not InvalidOperationException)
        {
            log.LogError(ex, "NP live TTN failed");
            throw new InvalidOperationException($"НП live помилка: {ex.Message}");
        }
    }

    public async Task<object> TrackAsync(string ttn)
    {
        var s = await db.Shipments.FirstOrDefaultAsync(x => x.Ttn == ttn);
        var settings = await SettingsAsync();
        var useLive = !settings.UseMockIntegrations
                      && !string.IsNullOrWhiteSpace(settings.NovaPoshtaApiKey)
                      && !string.IsNullOrWhiteSpace(ttn)
                      && !ttn.StartsWith("2045", StringComparison.Ordinal) // mock prefix heuristic still ok for real NP
                      && s?.ProviderResponse?.Contains("\"mode\":\"live\"") == true;

        if (useLive || (!settings.UseMockIntegrations && !string.IsNullOrWhiteSpace(settings.NovaPoshtaApiKey)
                        && s?.Carrier == ShipmentCarrier.NovaPoshta))
        {
            try
            {
                var resp = await NpCallAsync(settings.NovaPoshtaApiKey, "TrackingDocument", "getStatusDocuments",
                    new { Documents = new[] { new { DocumentNumber = ttn, Phone = "" } } });
                var data = resp.GetProperty("data");
                var statuses = new List<object>();
                string status = s?.Status ?? "unknown";
                if (data.GetArrayLength() > 0)
                {
                    var row = data[0];
                    status = row.TryGetProperty("Status", out var st) ? st.GetString() ?? status : status;
                    if (s is not null)
                    {
                        s.Status = status.Length > 64 ? status[..64] : status;
                        await db.SaveChangesAsync();
                    }
                    statuses.Add(new
                    {
                        date = row.TryGetProperty("StatusCode", out _) ? DateTime.UtcNow : DateTime.UtcNow,
                        text = status,
                        code = row.TryGetProperty("StatusCode", out var sc) ? sc.ToString() : null,
                        warehouse = row.TryGetProperty("WarehouseRecipient", out var wr) ? wr.GetString() : null
                    });
                }
                return new
                {
                    ttn,
                    mode = "live",
                    status,
                    statuses,
                    raw = data.GetArrayLength() > 0 ? data[0] : (object?)null,
                    shipment = s
                };
            }
            catch (Exception ex)
            {
                log.LogWarning(ex, "NP track failed for {Ttn}", ttn);
            }
        }

        return new
        {
            ttn,
            mode = "mock",
            status = s?.Status ?? "unknown",
            statuses = new[]
            {
                new { date = DateTime.UtcNow.AddDays(-1), text = "Створено" },
                new { date = DateTime.UtcNow.AddHours(-5), text = "Прибуло у відділення" },
                new { date = DateTime.UtcNow, text = s?.Status == "delivered" ? "Отримано" : "Очікує отримання" }
            },
            shipment = s
        };
    }

    public async Task<object> SearchCitiesAsync(string query)
    {
        var settings = await SettingsAsync();
        if (settings.UseMockIntegrations || string.IsNullOrWhiteSpace(settings.NovaPoshtaApiKey))
        {
            return new
            {
                mode = "mock",
                items = new[]
                {
                    new { refId = "mock-kyiv", name = "Київ", area = "Київська" },
                    new { refId = "mock-lviv", name = "Львів", area = "Львівська" },
                    new { refId = "mock-odesa", name = "Одеса", area = "Одеська" }
                }.Where(x => string.IsNullOrWhiteSpace(query)
                             || x.name.Contains(query, StringComparison.OrdinalIgnoreCase)).ToList()
            };
        }

        var resp = await NpCallAsync(settings.NovaPoshtaApiKey, "Address", "searchSettlements",
            new { CityName = query, Limit = "20", Page = "1" });
        var items = new List<object>();
        if (resp.GetProperty("data").GetArrayLength() > 0
            && resp.GetProperty("data")[0].TryGetProperty("Addresses", out var addrs))
        {
            foreach (var a in addrs.EnumerateArray().Take(20))
            {
                items.Add(new
                {
                    refId = a.TryGetProperty("DeliveryCity", out var dc) ? dc.GetString() : a.GetProperty("Ref").GetString(),
                    name = a.TryGetProperty("Present", out var p) ? p.GetString() : a.GetProperty("MainDescription").GetString(),
                    area = a.TryGetProperty("Area", out var ar) ? ar.GetString() : null
                });
            }
        }
        return new { mode = "live", items };
    }

    public async Task<object> SearchWarehousesAsync(string cityRef, string? query = null)
    {
        var settings = await SettingsAsync();
        if (settings.UseMockIntegrations || string.IsNullOrWhiteSpace(settings.NovaPoshtaApiKey))
        {
            return new
            {
                mode = "mock",
                items = new[]
                {
                    new { refId = "mock-wh-1", description = "Відділення №1 (mock)", number = "1" },
                    new { refId = "mock-wh-2", description = "Відділення №2 (mock)", number = "2" }
                }
            };
        }

        var resp = await NpCallAsync(settings.NovaPoshtaApiKey, "Address", "getWarehouses",
            new { CityRef = cityRef, Limit = "50", Page = "1", FindByString = query ?? "" });
        var items = resp.GetProperty("data").EnumerateArray().Take(50).Select(w => (object)new
        {
            refId = w.GetProperty("Ref").GetString(),
            description = w.TryGetProperty("Description", out var d) ? d.GetString() : null,
            number = w.TryGetProperty("Number", out var n) ? n.GetString() : null
        }).ToList();
        return new { mode = "live", items };
    }

    public async Task<List<Shipment>> ListAsync() =>
        await db.Shipments.OrderByDescending(s => s.CreatedAt).Take(100).ToListAsync();

    private async Task<JsonElement> NpCallAsync(string apiKey, string model, string method, object props)
    {
        var client = httpFactory.CreateClient("novaposhta");
        var payload = new
        {
            apiKey,
            modelName = model,
            calledMethod = method,
            methodProperties = props
        };
        using var content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
        using var resp = await client.PostAsync(NovaPoshtaApi.BaseUrl, content);
        var body = await resp.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement.Clone();
        if (root.TryGetProperty("success", out var ok) && ok.ValueKind == JsonValueKind.False)
        {
            var errs = root.TryGetProperty("errors", out var e) ? e.ToString() : body;
            throw new InvalidOperationException($"НП API {model}/{method}: {errs}");
        }
        return root;
    }

    private static string NormalizeUaPhone(string phone)
    {
        var digits = new string(phone.Where(char.IsDigit).ToArray());
        if (digits.StartsWith("380") && digits.Length >= 12) return digits;
        if (digits.StartsWith("0") && digits.Length == 10) return "38" + digits;
        if (digits.Length == 9) return "380" + digits;
        return string.IsNullOrEmpty(digits) ? "380000000000" : digits;
    }
}

public class MarketplaceService(AppDbContext db, IHttpClientFactory httpFactory, ILogger<MarketplaceService> log, SecretProtector secrets)
{
    private const string Mask = "********";

    public async Task<object> ConnectAsync(MarketplaceConnection conn)
    {
        if (conn.Id != Guid.Empty)
        {
            var existing = await db.MarketplaceConnections.FindAsync(conn.Id);
            if (existing is not null)
            {
                existing.Name = conn.Name;
                existing.Kind = conn.Kind;
                if (!string.IsNullOrWhiteSpace(conn.ApiKey) && conn.ApiKey != Mask)
                    existing.ApiKey = secrets.Protect(conn.ApiKey);
                if (!string.IsNullOrWhiteSpace(conn.ApiSecret) && conn.ApiSecret != Mask)
                    existing.ApiSecret = secrets.Protect(conn.ApiSecret);
                existing.ShopId = conn.ShopId;
                existing.IsActive = conn.IsActive;
                await db.SaveChangesAsync();
                return MaskConnection(existing);
            }
        }
        if (!string.IsNullOrWhiteSpace(conn.ApiKey) && conn.ApiKey != Mask)
            conn.ApiKey = secrets.Protect(conn.ApiKey);
        if (!string.IsNullOrWhiteSpace(conn.ApiSecret) && conn.ApiSecret != Mask)
            conn.ApiSecret = secrets.Protect(conn.ApiSecret);
        db.MarketplaceConnections.Add(conn);
        await db.SaveChangesAsync();
        return MaskConnection(conn);
    }

    public async Task<object> SyncAsync(Guid connectionId)
    {
        var conn = await db.MarketplaceConnections.FindAsync(connectionId)
            ?? throw new InvalidOperationException("Підключення не знайдено.");

        var settings = await db.IntegrationSettings.FirstOrDefaultAsync();
        var useLive = ! (settings?.UseMockIntegrations ?? true)
                      && !string.IsNullOrWhiteSpace(conn.ApiKey)
                      && conn.Kind == MarketplaceKind.Prom;

        if (useLive)
        {
            try
            {
                return await SyncPromLiveAsync(conn);
            }
            catch (Exception ex)
            {
                log.LogWarning(ex, "Prom live sync failed, falling back to enhanced mock");
                conn.LastSyncStatus = $"live error → mock: {ex.Message}";
            }
        }

        return await SyncMockAsync(conn);
    }

    private async Task<object> SyncPromLiveAsync(MarketplaceConnection conn)
    {
        var apiKey = secrets.Unprotect(conn.ApiKey);
        var client = httpFactory.CreateClient("prom");
        using var req = new HttpRequestMessage(HttpMethod.Get, "https://my.prom.ua/api/v1/orders/list?limit=50");
        req.Headers.TryAddWithoutValidation("Authorization", $"Bearer {apiKey}");
        using var resp = await client.SendAsync(req);
        var body = await resp.Content.ReadAsStringAsync();
        if (!resp.IsSuccessStatusCode)
            throw new InvalidOperationException($"Помилка Prom HTTP {(int)resp.StatusCode}: {body[..Math.Min(200, body.Length)]}");

        using var doc = JsonDocument.Parse(body);
        var ordersRoot = doc.RootElement;
        var list = ordersRoot.TryGetProperty("orders", out var o) ? o : ordersRoot;
        var imported = new List<MarketplaceOrder>();
        var skipped = 0;

        if (list.ValueKind == JsonValueKind.Array)
        {
            foreach (var orderEl in list.EnumerateArray())
            {
                var ext = orderEl.TryGetProperty("id", out var idEl)
                    ? idEl.ToString()
                    : orderEl.TryGetProperty("order_id", out var oid) ? oid.ToString() : null;
                if (string.IsNullOrWhiteSpace(ext)) continue;

                if (await db.MarketplaceOrders.AnyAsync(x => x.ConnectionId == conn.Id && x.ExternalId == ext))
                {
                    skipped++;
                    continue;
                }

                var clientName = orderEl.TryGetProperty("client_first_name", out var fn)
                    ? $"{fn.GetString()} {(orderEl.TryGetProperty("client_last_name", out var ln) ? ln.GetString() : "")}".Trim()
                    : orderEl.TryGetProperty("client_name", out var cn) ? cn.GetString() ?? "Клієнт Prom" : "Клієнт Prom";
                var phone = orderEl.TryGetProperty("phone", out var ph) ? ph.GetString()
                    : orderEl.TryGetProperty("client_phone", out var cph) ? cph.GetString() : null;
                var total = orderEl.TryGetProperty("price", out var pr) ? ParseDecimal(pr)
                    : orderEl.TryGetProperty("full_price", out var fp) ? ParseDecimal(fp) : 0m;

                var items = new List<object>();
                if (orderEl.TryGetProperty("products", out var products) && products.ValueKind == JsonValueKind.Array)
                {
                    foreach (var p in products.EnumerateArray())
                    {
                        var name = p.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
                        var sku = p.TryGetProperty("sku", out var s) ? s.GetString()
                            : p.TryGetProperty("external_id", out var e) ? e.GetString() : null;
                        var barcode = p.TryGetProperty("barcode", out var b) ? b.GetString() : null;
                        var qty = p.TryGetProperty("quantity", out var q) ? ParseDecimal(q) : 1m;
                        var price = p.TryGetProperty("price", out var pp) ? ParseDecimal(pp) : 0m;
                        var matched = await MatchProductAsync(sku, barcode, name);
                        items.Add(new
                        {
                            productId = matched?.Id,
                            name = matched?.Name ?? name,
                            article = sku,
                            barcode,
                            qty,
                            price,
                            matched = matched is not null
                        });
                    }
                }

                if (total <= 0 && items.Count > 0)
                    total = items.Sum(i =>
                    {
                        var el = JsonSerializer.SerializeToElement(i);
                        return el.GetProperty("qty").GetDecimal() * el.GetProperty("price").GetDecimal();
                    });

                var status = orderEl.TryGetProperty("status", out var st) ? st.GetString() ?? "new" : "new";
                var mo = new MarketplaceOrder
                {
                    ConnectionId = conn.Id,
                    ExternalId = ext!,
                    Status = MapPromStatus(status),
                    CustomerName = clientName ?? "Клієнт Prom",
                    CustomerPhone = phone,
                    Total = total,
                    ItemsJson = JsonSerializer.Serialize(items),
                    ExternalCreatedAt = orderEl.TryGetProperty("date_created", out var dc)
                        && DateTime.TryParse(dc.GetString(), out var dt) ? dt.ToUniversalTime() : DateTime.UtcNow
                };
                db.MarketplaceOrders.Add(mo);
                imported.Add(mo);
            }
        }

        conn.LastSyncAt = DateTime.UtcNow;
        conn.LastSyncStatus = $"live: +{imported.Count}, skip {skipped}";
        await db.SaveChangesAsync();
        return new { mode = "live", conn.LastSyncAt, conn.LastSyncStatus, orders = imported, skipped };
    }

    private async Task<object> SyncMockAsync(MarketplaceConnection conn)
    {
        var orders = new List<MarketplaceOrder>();
        var products = await db.Products.Where(p => p.IsActive).OrderBy(p => p.Name).Take(5).ToListAsync();
        if (products.Count == 0)
            throw new InvalidOperationException("Немає активних товарів для mock-замовлень.");

        for (var i = 0; i < 3; i++)
        {
            var ext = $"{conn.Kind}-{DateTime.UtcNow:yyyyMMddHHmm}-{Random.Shared.Next(1000, 9999)}-{i}";
            if (await db.MarketplaceOrders.AnyAsync(o => o.ConnectionId == conn.Id && o.ExternalId == ext))
                continue;

            var pick = products.Skip(i % products.Count).Take(Math.Min(2, products.Count)).ToList();
            if (pick.Count == 0) pick = products.Take(1).ToList();
            var items = pick.Select((p, idx) => new
            {
                productId = p.Id,
                name = p.Name,
                article = p.Article,
                barcode = p.Barcode,
                qty = idx + 1,
                price = p.RetailPrice,
                matched = true
            }).ToList();

            var order = new MarketplaceOrder
            {
                ConnectionId = conn.Id,
                ExternalId = ext,
                Status = i == 2 ? "processing" : "new",
                CustomerName = $"Клієнт {conn.Kind} {i + 1}",
                CustomerPhone = $"+38067{Random.Shared.Next(1000000, 9999999)}",
                Total = items.Sum(x => x.price * x.qty),
                ItemsJson = JsonSerializer.Serialize(items),
                ExternalCreatedAt = DateTime.UtcNow.AddHours(-i * 3)
            };
            db.MarketplaceOrders.Add(order);
            orders.Add(order);
        }

        conn.LastSyncAt = DateTime.UtcNow;
        conn.LastSyncStatus = $"mock: imported {orders.Count}";
        await db.SaveChangesAsync();
        return new { mode = "mock", conn.LastSyncAt, conn.LastSyncStatus, orders };
    }

    public async Task<Document> ImportOrderToSaleAsync(Guid orderId, Guid warehouseId, Guid userId, SequenceService seq, bool createPartner = true)
    {
        var order = await db.MarketplaceOrders.Include(o => o.Connection).FirstOrDefaultAsync(o => o.Id == orderId)
            ?? throw new InvalidOperationException("Замовлення не знайдено.");
        if (order.LinkedDocumentId.HasValue)
            throw new InvalidOperationException("Уже імпортовано.");
        if (order.Status is "cancelled" or "canceled")
            throw new InvalidOperationException("Скасоване замовлення не імпортується.");

        var items = JsonSerializer.Deserialize<List<JsonElement>>(order.ItemsJson) ?? [];
        if (items.Count == 0)
            throw new InvalidOperationException("Порожній склад замовлення.");

        Guid? partnerId = null;
        if (createPartner && !string.IsNullOrWhiteSpace(order.CustomerPhone))
        {
            var phone = order.CustomerPhone.Trim();
            var partner = await db.Partners.FirstOrDefaultAsync(p => p.Phone == phone);
            if (partner is null)
            {
                partner = new Partner
                {
                    Name = string.IsNullOrWhiteSpace(order.CustomerName) ? phone : order.CustomerName,
                    Kind = PartnerKind.Customer,
                    Phone = phone,
                    IsActive = true
                };
                db.Partners.Add(partner);
                await db.SaveChangesAsync();
            }
            partnerId = partner.Id;
        }

        var number = await seq.NextDocumentNumberAsync(DocumentType.Sale);
        var doc = new Document
        {
            Type = DocumentType.Sale,
            Number = number,
            WarehouseId = warehouseId,
            PartnerId = partnerId,
            Status = DocumentStatus.Draft,
            CreatedByUserId = userId,
            Comment = $"{order.Connection?.Kind ?? MarketplaceKind.Prom} #{order.ExternalId}",
            TotalAmount = order.Total
        };

        var n = 1;
        decimal total = 0;
        foreach (var it in items)
        {
            Guid productId;
            if (it.TryGetProperty("productId", out var pid) && pid.ValueKind != JsonValueKind.Null
                && Guid.TryParse(pid.ToString(), out var g) && g != Guid.Empty)
            {
                productId = g;
            }
            else
            {
                var article = it.TryGetProperty("article", out var a) ? a.GetString() : null;
                var barcode = it.TryGetProperty("barcode", out var b) ? b.GetString() : null;
                var name = it.TryGetProperty("name", out var nm) ? nm.GetString() : null;
                var matched = await MatchProductAsync(article, barcode, name)
                    ?? throw new InvalidOperationException($"Товар не зіставлено: {name ?? article ?? barcode ?? "?"}.");
                productId = matched.Id;
            }

            var qty = it.TryGetProperty("qty", out var q) ? ParseDecimal(q) : 1m;
            var price = it.TryGetProperty("price", out var p) ? ParseDecimal(p) : 0m;
            if (qty <= 0) continue;
            var amount = Math.Round(qty * price, 2, MidpointRounding.AwayFromZero);
            total += amount;
            doc.Lines.Add(new DocumentLine
            {
                ProductId = productId,
                Quantity = qty,
                Price = price,
                Amount = amount,
                LineNo = n++
            });
        }

        if (doc.Lines.Count == 0)
            throw new InvalidOperationException("Жодного рядка не вдалося імпортувати.");

        doc.TotalAmount = total > 0 ? total : order.Total;
        db.Documents.Add(doc);
        await db.SaveChangesAsync();
        order.LinkedDocumentId = doc.Id;
        order.Status = "imported";
        await db.SaveChangesAsync();
        return doc;
    }

    public async Task<object> BulkImportAsync(IEnumerable<Guid> orderIds, Guid warehouseId, Guid userId, SequenceService seq)
    {
        var ok = new List<object>();
        var errors = new List<object>();
        foreach (var id in orderIds.Distinct())
        {
            try
            {
                var doc = await ImportOrderToSaleAsync(id, warehouseId, userId, seq);
                ok.Add(new { orderId = id, documentId = doc.Id, number = doc.Number });
            }
            catch (Exception ex)
            {
                errors.Add(new { orderId = id, error = ex.Message });
            }
        }
        return new { imported = ok.Count, failed = errors.Count, ok, errors };
    }

    public async Task<MarketplaceOrder> SetStatusAsync(Guid orderId, string status)
    {
        var order = await db.MarketplaceOrders.FindAsync(orderId)
            ?? throw new InvalidOperationException("Замовлення не знайдено.");
        order.Status = status.Trim().ToLowerInvariant();
        await db.SaveChangesAsync();
        return order;
    }

    public async Task<List<MarketplaceOrder>> OrdersAsync(string? status = null)
    {
        var q = db.MarketplaceOrders.Include(o => o.Connection).AsQueryable();
        if (!string.IsNullOrWhiteSpace(status) && status != "all")
            q = q.Where(o => o.Status == status);
        return await q.OrderByDescending(o => o.ImportedAt).Take(200).ToListAsync();
    }

    public async Task<List<object>> ConnectionsAsync() =>
        (await db.MarketplaceConnections.AsNoTracking().OrderBy(c => c.Name).ToListAsync())
        .Select(MaskConnection)
        .ToList();

    private static object MaskConnection(MarketplaceConnection c) => new
    {
        c.Id,
        c.Name,
        c.Kind,
        apiKey = string.IsNullOrEmpty(c.ApiKey) ? null : Mask,
        apiSecret = string.IsNullOrEmpty(c.ApiSecret) ? null : Mask,
        hasApiKey = !string.IsNullOrEmpty(c.ApiKey),
        hasApiSecret = !string.IsNullOrEmpty(c.ApiSecret),
        c.ShopId,
        c.IsActive,
        c.LastSyncAt,
        c.LastSyncStatus
    };

    private async Task<Product?> MatchProductAsync(string? sku, string? barcode, string? name)
    {
        if (!string.IsNullOrWhiteSpace(barcode))
        {
            var byBar = await db.Products.FirstOrDefaultAsync(p => p.IsActive && p.Barcode == barcode);
            if (byBar is not null) return byBar;
        }
        if (!string.IsNullOrWhiteSpace(sku))
        {
            var byArt = await db.Products.FirstOrDefaultAsync(p => p.IsActive && p.Article == sku);
            if (byArt is not null) return byArt;
        }
        if (!string.IsNullOrWhiteSpace(name))
        {
            var byName = await db.Products.FirstOrDefaultAsync(p => p.IsActive && p.Name == name);
            if (byName is not null) return byName;
        }
        return null;
    }

    private static string MapPromStatus(string status) => status.ToLowerInvariant() switch
    {
        "pending" or "received" or "new" => "new",
        "paid" or "processing" or "prepared" => "processing",
        "delivered" or "completed" or "done" => "done",
        "canceled" or "cancelled" or "rejected" => "cancelled",
        _ => status.ToLowerInvariant()
    };

    private static decimal ParseDecimal(JsonElement el) => el.ValueKind switch
    {
        JsonValueKind.Number => el.GetDecimal(),
        JsonValueKind.String when decimal.TryParse(el.GetString(),
            System.Globalization.NumberStyles.Any,
            System.Globalization.CultureInfo.InvariantCulture, out var d) => d,
        _ => 0m
    };
}

public class MessagingService(AppDbContext db)
{
    public async Task<MessageCampaign> SendCampaignAsync(string name, MessageChannel channel, string body, List<Guid>? partnerIds)
    {
        var partners = partnerIds is { Count: > 0 }
            ? await db.Partners.Where(p => partnerIds.Contains(p.Id)).ToListAsync()
            : await db.Partners.Where(p => p.IsActive && p.Kind != PartnerKind.Supplier).Take(50).ToListAsync();

        var campaign = new MessageCampaign
        {
            Name = name,
            Channel = channel,
            Body = body,
            Recipients = partners.Count
        };
        db.MessageCampaigns.Add(campaign);

        foreach (var p in partners)
        {
            var address = channel == MessageChannel.Email ? (p.Email ?? "") : (p.Phone ?? "");
            if (string.IsNullOrWhiteSpace(address))
            {
                campaign.Failed++;
                continue;
            }
            var msg = new OutboundMessage
            {
                CampaignId = campaign.Id,
                PartnerId = p.Id,
                Channel = channel,
                Address = address,
                Body = body.Replace("{name}", p.Name).Replace("{bonus}", p.BonusBalance.ToString("0.##")),
                Status = MessageStatus.Sent,
                ProviderId = $"MOCK-{Guid.NewGuid():N}"[..16],
                SentAt = DateTime.UtcNow
            };
            db.OutboundMessages.Add(msg);
            campaign.Sent++;
        }
        await db.SaveChangesAsync();
        return campaign;
    }

    public async Task<List<MessageCampaign>> CampaignsAsync() =>
        await db.MessageCampaigns.OrderByDescending(c => c.CreatedAt).Take(50).ToListAsync();
}

public class BankService(AppDbContext db, PeriodService? periods = null, AuditService? audit = null)
{
    public async Task<List<BankStatement>> ImportMockAsync(BankProvider provider, int count = 5)
    {
        var list = new List<BankStatement>();
        for (var i = 0; i < count; i++)
        {
            var ext = $"{provider}-{DateTime.UtcNow:yyyyMMdd}-{Random.Shared.Next(100000, 999999)}-{i}";
            if (await db.BankStatements.AnyAsync(b => b.Provider == provider && b.ExternalId == ext))
                continue;
            var st = new BankStatement
            {
                Provider = provider,
                ExternalId = ext,
                OperationDate = DateTime.UtcNow.Date.AddDays(-i),
                Amount = Random.Shared.Next(100, 5000) + Random.Shared.Next(0, 99) / 100m,
                CounterpartName = i % 2 == 0 ? "ФОП Оптовий Клієнт" : "ТОВ Постачальник Приклад",
                Description = provider == BankProvider.Privat24 ? "Приват24 виписка" : "Monobank виписка"
            };
            db.BankStatements.Add(st);
            list.Add(st);
        }
        await db.SaveChangesAsync();
        return list;
    }

    public async Task<int> AutoMatchAsync()
    {
        if (periods is not null) await periods.EnsureNotClosedAsync(DateTime.UtcNow);
        var unmatched = await db.BankStatements.Where(b => !b.Matched).ToListAsync();
        var invoices = await db.Documents
            .Include(d => d.Partner)
            .Where(d => d.Type == DocumentType.Invoice && d.Status == DocumentStatus.Posted
                        && d.InvoiceStage != InvoiceStage.Paid && d.InvoiceStage != InvoiceStage.Cancelled)
            .ToListAsync();
        var matched = 0;
        foreach (var st in unmatched)
        {
            var inv = invoices.FirstOrDefault(i =>
            {
                var due = i.TotalAmount - (i.PaidCash + i.PaidCard + i.PaidBonus + i.PaidGiftCert);
                if (due <= 0 || Math.Abs(due - st.Amount) >= 0.01m) return false;
                var refMatch = !string.IsNullOrWhiteSpace(st.Description)
                               && st.Description.Contains(i.Number, StringComparison.OrdinalIgnoreCase);
                var partnerMatch = i.Partner is not null
                                   && !string.IsNullOrWhiteSpace(st.CounterpartName)
                                   && (st.CounterpartName.Contains(i.Partner.Name, StringComparison.OrdinalIgnoreCase)
                                       || i.Partner.Name.Contains(st.CounterpartName, StringComparison.OrdinalIgnoreCase));
                return refMatch || partnerMatch;
            });
            if (inv is null) continue;
            st.Matched = true;
            st.MatchedDocumentId = inv.Id;
            inv.PaidCard += st.Amount;
            if (inv.PaidCash + inv.PaidCard + inv.PaidBonus + inv.PaidGiftCert >= inv.TotalAmount)
                inv.InvoiceStage = InvoiceStage.Paid;
            matched++;
        }
        await db.SaveChangesAsync();
        if (audit is not null && matched > 0)
            await audit.LogAsync(null, "bank_automatch", "BankStatement", null, $"matched={matched}");
        return matched;
    }

    public async Task<List<BankStatement>> ListAsync() =>
        await db.BankStatements.OrderByDescending(b => b.OperationDate).Take(100).ToListAsync();
}

public class TaxService(AppDbContext db, PeriodService? periods = null)
{
    public async Task<TaxInvoice> CreateFromDocumentAsync(Guid documentId, decimal vatRate = 20)
    {
        if (vatRate < 0 || vatRate > 100)
            throw new InvalidOperationException("Ставка ПДВ має бути від 0 до 100%.");
        if (periods is not null) await periods.EnsureNotClosedAsync(DateTime.UtcNow);

        var doc = await db.Documents.Include(d => d.Lines).Include(d => d.Partner)
            .FirstOrDefaultAsync(d => d.Id == documentId)
            ?? throw new InvalidOperationException("Документ не знайдено.");

        if (doc.Status != DocumentStatus.Posted)
            throw new InvalidOperationException("Податкову накладну можна створити лише для проведеного документа.");

        if (await db.TaxInvoices.AnyAsync(t => t.SourceDocumentId == doc.Id))
            throw new InvalidOperationException("Податкова накладна для цього документа вже існує.");

        var total = doc.TotalAmount;
        var without = Math.Round(total * 100 / (100 + vatRate), 2, MidpointRounding.AwayFromZero);
        var vat = total - without;
        var c = await db.SequenceCounters.FirstOrDefaultAsync(x => x.Name == "doc.tax");
        if (c is null) { c = new SequenceCounter { Name = "doc.tax", Value = 0 }; db.SequenceCounters.Add(c); }
        c.Value++;

        var ti = new TaxInvoice
        {
            Number = $"ПН-{c.Value:D6}",
            PartnerId = doc.PartnerId,
            SourceDocumentId = doc.Id,
            AmountWithoutVat = without,
            VatAmount = vat,
            TotalWithVat = total,
            VatRate = vatRate,
            IsFiscalStock = true,
            Status = "issued",
            XmlPayload = BuildXml(c.Value, doc, without, vat, total, vatRate)
        };
        db.TaxInvoices.Add(ti);
        await db.SaveChangesAsync();
        return ti;
    }

    private static string BuildXml(int n, Document doc, decimal without, decimal vat, decimal total, decimal rate)
    {
        var sb = new StringBuilder();
        sb.AppendLine(@"<?xml version=""1.0"" encoding=""UTF-8""?>");
        sb.AppendLine("<TaxInvoice>");
        sb.AppendLine($"  <Number>{n}</Number>");
        sb.AppendLine($"  <Document>{System.Security.SecurityElement.Escape(doc.Number)}</Document>");
        sb.AppendLine($"  <AmountWithoutVat>{without:0.00}</AmountWithoutVat>");
        sb.AppendLine($"  <VatRate>{rate}</VatRate>");
        sb.AppendLine($"  <VatAmount>{vat:0.00}</VatAmount>");
        sb.AppendLine($"  <Total>{total:0.00}</Total>");
        sb.AppendLine($"  <StockForm>F1</StockForm>");
        sb.AppendLine("</TaxInvoice>");
        return sb.ToString();
    }

    public async Task<List<TaxInvoice>> ListAsync() =>
        await db.TaxInvoices.Include(t => t.Partner).OrderByDescending(t => t.CreatedAt).Take(100).ToListAsync();
}

/// <summary>
/// Checkbox adapter (хвилі 8–9): simulate або live через cashier/signin + access_token + sell.
/// </summary>
public class CheckboxPrroProvider(
    IHttpClientFactory httpFactory,
    CheckboxSessionService sessions,
    ILogger<CheckboxPrroProvider> log) : IPrroProvider
{
    public string Name => "Checkbox";

    public async Task<PrroResult> FiscalizeSaleAsync(Document doc, PrroSettings settings)
    {
        if (string.IsNullOrWhiteSpace(settings.LicenseKey))
            return new PrroResult(false, null, null, null, null, "Немає license key Checkbox (Mock або вкажіть ключ)");

        if (!settings.LiveMode)
            return Simulate("SELL", doc, settings);

        return await LiveSellAsync(doc, settings, isReturn: false);
    }

    public async Task<PrroResult> FiscalizeReturnAsync(Document doc, PrroSettings settings)
    {
        if (string.IsNullOrWhiteSpace(settings.LicenseKey))
            return new PrroResult(false, null, null, null, null, "Немає license key Checkbox");

        if (!settings.LiveMode)
            return Simulate("RETURN", doc, settings);

        return await LiveSellAsync(doc, settings, isReturn: true);
    }

    private static PrroResult Simulate(string type, Document doc, PrroSettings settings)
    {
        var id = Guid.NewGuid().ToString();
        var fiscal = $"CBX{DateTime.UtcNow:yyMMddHHmmss}{Random.Shared.Next(10, 99)}";
        var qr = $"https://check.checkbox.ua/{fiscal}";
        var raw = JsonSerializer.Serialize(new
        {
            provider = "Checkbox",
            mode = "simulate",
            type,
            id,
            fiscal_code = fiscal,
            goods = BuildGoods(doc, type == "RETURN"),
            discounts = BuildReceiptDiscounts(doc),
            payments = BuildPayments(doc),
            cashier = settings.CashierName
        });
        return new PrroResult(true, id, fiscal, qr, raw, null);
    }

    private async Task<PrroResult> LiveSellAsync(Document doc, PrroSettings settings, bool isReturn)
    {
        var (ok, token, err, signRaw) = await sessions.EnsureAccessTokenAsync(settings);
        if (!ok || string.IsNullOrWhiteSpace(token))
            return new PrroResult(false, null, null, null, signRaw, err ?? "Sign-in failed");

        // best-effort open shift
        await sessions.EnsureShiftOpenAsync(settings, token);

        var baseUrl = (settings.ApiBaseUrl ?? "https://api.checkbox.in.ua/api/v1").TrimEnd('/');
        var client = httpFactory.CreateClient("checkbox");

        var payload = new
        {
            goods = BuildGoods(doc, isReturn),
            discounts = BuildReceiptDiscounts(doc),
            payments = BuildPayments(doc)
        };

        try
        {
            var path = isReturn ? "receipts/sell-return" : "receipts/sell";
            using var req = new HttpRequestMessage(HttpMethod.Post, $"{baseUrl}/{path}")
            {
                Content = JsonContent.Create(payload)
            };
            req.Headers.TryAddWithoutValidation("Authorization", $"Bearer {token}");
            req.Headers.TryAddWithoutValidation("X-Client-Name", "SoftForTorg");
            req.Headers.TryAddWithoutValidation("X-Client-Version", "1.5.0");

            using var res = await client.SendAsync(req);
            var raw = await res.Content.ReadAsStringAsync();
            if (!res.IsSuccessStatusCode)
            {
                // token expired? invalidate once and retry sign-in once
                if ((int)res.StatusCode is 401 or 403)
                {
                    sessions.Invalidate(settings);
                    var retry = await sessions.EnsureAccessTokenAsync(settings);
                    if (retry.Ok && retry.AccessToken is not null)
                    {
                        using var req2 = new HttpRequestMessage(HttpMethod.Post, $"{baseUrl}/{path}")
                        {
                            Content = JsonContent.Create(payload)
                        };
                        req2.Headers.TryAddWithoutValidation("Authorization", $"Bearer {retry.AccessToken}");
                        using var res2 = await client.SendAsync(req2);
                        var raw2 = await res2.Content.ReadAsStringAsync();
                        if (res2.IsSuccessStatusCode)
                            return ParseOk(raw2);
                        return new PrroResult(false, null, null, null, raw2,
                            CheckboxSessionService.MapFriendlyError(isReturn ? "return" : "sell", (int)res2.StatusCode, raw2));
                    }
                }

                log.LogWarning("Checkbox HTTP {Status}: {Body}", (int)res.StatusCode, raw);
                return new PrroResult(false, null, null, null, raw,
                    CheckboxSessionService.MapFriendlyError(isReturn ? "return" : "sell", (int)res.StatusCode, raw));
            }

            return ParseOk(raw);
        }
        catch (Exception ex)
        {
            log.LogError(ex, "Checkbox live call failed");
            return new PrroResult(false, null, null, null, null,
                CheckboxSessionService.MapFriendlyError(isReturn ? "return" : "sell", 0, ex.Message));
        }
    }

    private static PrroResult ParseOk(string raw)
    {
        using var docJson = JsonDocument.Parse(string.IsNullOrWhiteSpace(raw) ? "{}" : raw);
        var root = docJson.RootElement;
        var id = root.TryGetProperty("id", out var idEl) ? idEl.GetString() : Guid.NewGuid().ToString();
        string? fiscal = null;
        if (root.TryGetProperty("fiscal_code", out var fc)) fiscal = fc.GetString();
        string? qr = null;
        if (root.TryGetProperty("tax_url", out var turl)) qr = turl.GetString();
        return new PrroResult(true, id, fiscal, qr, raw, null);
    }

    private static object[] BuildGoods(Document doc, bool isReturn) =>
        doc.Lines.Select(l =>
        {
            var grossKop = (int)Math.Round(l.Price * l.Quantity * 100m, 0, MidpointRounding.AwayFromZero);
            var netKop = (int)Math.Round(l.Amount * 100m, 0, MidpointRounding.AwayFromZero);
            var discKop = Math.Max(0, grossKop - netKop);
            return (object)new
            {
                good = new
                {
                    code = l.ProductId.ToString("N")[..16],
                    name = TruncateName(l.Product?.Name ?? "Товар"),
                    price = (int)Math.Round(l.Price * 100m, 0, MidpointRounding.AwayFromZero)
                },
                quantity = Math.Max(1, (int)Math.Round(l.Quantity * 1000m, 0, MidpointRounding.AwayFromZero)),
                is_return = isReturn,
                discounts = discKop > 0
                    ? new[] { new { type = "DISCOUNT", mode = "VALUE", value = discKop } }
                    : Array.Empty<object>()
            };
        }).ToArray();

    private static object[] BuildReceiptDiscounts(Document doc)
    {
        var nonMonKop = (int)Math.Round((doc.PaidBonus + doc.PaidGiftCert) * 100m, 0, MidpointRounding.AwayFromZero);
        if (nonMonKop <= 0) return [];
        var totalKop = (int)Math.Round(doc.TotalAmount * 100m, 0, MidpointRounding.AwayFromZero);
        return [new { type = "DISCOUNT", mode = "VALUE", value = Math.Min(totalKop, nonMonKop) }];
    }

    private static object[] BuildPayments(Document doc)
    {
        var totalKop = (int)Math.Round(doc.TotalAmount * 100m, 0, MidpointRounding.AwayFromZero);
        var nonMonKop = Math.Min(totalKop, (int)Math.Round((doc.PaidBonus + doc.PaidGiftCert) * 100m, 0, MidpointRounding.AwayFromZero));
        var dueKop = Math.Max(0, totalKop - nonMonKop);

        var cardKop = Math.Min(dueKop, Math.Max(0, (int)Math.Round(doc.PaidCard * 100m, 0, MidpointRounding.AwayFromZero)));
        var cashKop = Math.Min(Math.Max(0, dueKop - cardKop), Math.Max(0, (int)Math.Round(doc.PaidCash * 100m, 0, MidpointRounding.AwayFromZero)));

        var list = new List<object>();
        if (cashKop > 0)
            list.Add(new { type = "CASH", value = cashKop });
        if (cardKop > 0)
            list.Add(new { type = "CASHLESS", value = cardKop });
        if (list.Count == 0 && dueKop > 0)
            list.Add(new { type = "CASH", value = dueKop });
        return list.ToArray();
    }

    private static string TruncateName(string s) => s.Length > 128 ? s[..128] : s;
    private static string Truncate(string s, int n) => s.Length <= n ? s : s[..n] + "…";
}
