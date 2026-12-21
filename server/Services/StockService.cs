using Microsoft.EntityFrameworkCore;
using SoftForTorg.Server.Data;
using SoftForTorg.Server.Domain;
using SoftForTorg.Shared;

namespace SoftForTorg.Server.Services;

public class StockService(AppDbContext db, IConfiguration config)
{
    /// <summary>Хвиля 14: за замовчуванням заборона від’ємного залишку.</summary>
    public bool AllowNegativeStock =>
        string.Equals(config["Stock:AllowNegative"], "true", StringComparison.OrdinalIgnoreCase);

    public async Task ApplyDocumentAsync(Document doc)
    {
        switch (doc.Type)
        {
            case DocumentType.Transfer:
                await ApplyTransferAsync(doc);
                return;
            case DocumentType.Invoice when doc.InvoiceStage == InvoiceStage.Reserved:
                await ApplyReserveAsync(doc);
                return;
            case DocumentType.InvoiceShipment:
                await ApplyInvoiceShipmentAsync(doc);
                return;
            case DocumentType.Assembly:
                await ApplyAssemblyAsync(doc);
                return;
            case DocumentType.StoreOrder:
            case DocumentType.TaxInvoice:
            case DocumentType.Repair:
                return;
            case DocumentType.ProductionAct:
                // handled by ProductionService
                return;
        }

        var pIds = doc.Lines.Select(l => l.ProductId).Distinct().ToList();
        var serviceIds = pIds.Count == 0
            ? new HashSet<Guid>()
            : (await db.Products.AsNoTracking()
                .Where(p => pIds.Contains(p.Id) && p.IsService)
                .Select(p => p.Id)
                .ToListAsync()).ToHashSet();

        foreach (var line in doc.Lines.OrderBy(l => l.LineNo))
        {
            if (serviceIds.Contains(line.ProductId) && doc.Type is not DocumentType.Revaluation)
                continue;
            switch (doc.Type)
            {
                case DocumentType.Receipt:
                    await MoveInAsync(doc.WarehouseId, doc, line, line.PurchasePrice > 0 ? line.PurchasePrice : line.Price);
                    break;
                case DocumentType.Sale:
                case DocumentType.WriteOff:
                case DocumentType.SupplierReturn:
                    await MoveOutAsync(doc.WarehouseId, doc, line, checkReserved: true);
                    break;
                case DocumentType.CustomerReturn:
                    await MoveInAsync(doc.WarehouseId, doc, line,
                        line.PurchasePrice > 0 ? line.PurchasePrice : await GetAvgCostAsync(doc.WarehouseId, line.ProductId));
                    break;
                case DocumentType.Inventory:
                    await AdjustToAsync(doc, line);
                    break;
                case DocumentType.Revaluation:
                    await ApplyRevaluationAsync(line);
                    break;
                default:
                    throw new InvalidOperationException($"Тип документа {doc.Type} ще не підтримує складські рухи.");
            }
        }
    }

    private async Task ApplyTransferAsync(Document doc)
    {
        if (!doc.TargetWarehouseId.HasValue)
            throw new InvalidOperationException("Для переміщення вкажіть склад призначення.");
        if (doc.TargetWarehouseId == doc.WarehouseId)
            throw new InvalidOperationException("Склади відправлення і призначення мають відрізнятись.");

        foreach (var line in doc.Lines.OrderBy(l => l.LineNo))
        {
            var cost = await MoveOutAsync(doc.WarehouseId, doc, line, checkReserved: true);
            line.PurchasePrice = cost;
            await MoveInAsync(doc.TargetWarehouseId.Value, doc, line, cost);
        }
    }

    private async Task ApplyReserveAsync(Document doc)
    {
        foreach (var line in doc.Lines.OrderBy(l => l.LineNo))
        {
            var balance = await GetOrCreateBalanceAsync(doc.WarehouseId, line.ProductId);
            var available = balance.Quantity - balance.ReservedQuantity;
            if (available < line.Quantity)
                throw new InvalidOperationException(
                    $"Недостатньо вільного товару для резерву. Потрібно {line.Quantity}, вільно {available}.");

            balance.ReservedQuantity += line.Quantity;
            balance.UpdatedAt = DateTime.UtcNow;

            db.StockMovements.Add(new StockMovement
            {
                WarehouseId = doc.WarehouseId,
                ProductId = line.ProductId,
                DocumentId = doc.Id,
                DocumentLineId = line.Id,
                Kind = StockMovementKind.Reserve,
                Quantity = line.Quantity,
                UnitCost = balance.AvgPurchasePrice,
                OccurredAt = doc.PostedAt ?? DateTime.UtcNow
            });
        }
    }

    public async Task ReleaseReservationAsync(Document invoice)
    {
        foreach (var line in invoice.Lines)
        {
            var unshipped = line.Quantity - line.ShippedQuantity;
            if (unshipped <= 0) continue;
            var balance = await GetOrCreateBalanceAsync(invoice.WarehouseId, line.ProductId);
            balance.ReservedQuantity = Math.Max(0, balance.ReservedQuantity - unshipped);
            balance.UpdatedAt = DateTime.UtcNow;
            db.StockMovements.Add(new StockMovement
            {
                WarehouseId = invoice.WarehouseId,
                ProductId = line.ProductId,
                DocumentId = invoice.Id,
                DocumentLineId = line.Id,
                Kind = StockMovementKind.Unreserve,
                Quantity = unshipped,
                UnitCost = balance.AvgPurchasePrice,
                OccurredAt = DateTime.UtcNow
            });
        }
    }

    private async Task ApplyInvoiceShipmentAsync(Document ship)
    {
        if (!ship.RelatedDocumentId.HasValue)
            throw new InvalidOperationException("Відвантаження має посилатись на рахунок.");

        var invoice = await db.Documents.Include(d => d.Lines)
            .FirstOrDefaultAsync(d => d.Id == ship.RelatedDocumentId.Value)
            ?? throw new InvalidOperationException("Рахунок не знайдено.");

        if (invoice.Type != DocumentType.Invoice)
            throw new InvalidOperationException("Пов'язаний документ не є рахунком.");

        foreach (var line in ship.Lines.OrderBy(l => l.LineNo))
        {
            var invLine = invoice.Lines.FirstOrDefault(l => l.ProductId == line.ProductId)
                ?? throw new InvalidOperationException("Товар відсутній у рахунку.");
            var left = invLine.Quantity - invLine.ShippedQuantity;
            if (line.Quantity > left)
                throw new InvalidOperationException($"Перевищення рахунку: лишилось {left}.");

            // Знімаємо резерв і списуємо
            var balance = await GetOrCreateBalanceAsync(ship.WarehouseId, line.ProductId);
            balance.ReservedQuantity = Math.Max(0, balance.ReservedQuantity - line.Quantity);
            if (balance.Quantity < line.Quantity)
                throw new InvalidOperationException("Недостатньо на складі для відвантаження.");
            var cost = balance.AvgPurchasePrice;
            balance.Quantity -= line.Quantity;
            balance.UpdatedAt = DateTime.UtcNow;
            line.PurchasePrice = cost;

            invLine.ShippedQuantity += line.Quantity;

            db.StockMovements.Add(new StockMovement
            {
                WarehouseId = ship.WarehouseId,
                ProductId = line.ProductId,
                DocumentId = ship.Id,
                DocumentLineId = line.Id,
                Kind = StockMovementKind.Out,
                Quantity = line.Quantity,
                UnitCost = cost,
                OccurredAt = ship.PostedAt ?? DateTime.UtcNow
            });
            db.StockMovements.Add(new StockMovement
            {
                WarehouseId = ship.WarehouseId,
                ProductId = line.ProductId,
                DocumentId = ship.Id,
                DocumentLineId = line.Id,
                Kind = StockMovementKind.Unreserve,
                Quantity = line.Quantity,
                UnitCost = cost,
                OccurredAt = ship.PostedAt ?? DateTime.UtcNow
            });
        }

        var allShipped = invoice.Lines.All(l => l.ShippedQuantity >= l.Quantity);
        var anyShipped = invoice.Lines.Any(l => l.ShippedQuantity > 0);
        invoice.InvoiceStage = allShipped ? InvoiceStage.Shipped
            : anyShipped ? InvoiceStage.PartiallyShipped
            : InvoiceStage.Reserved;
    }

    private async Task ApplyAssemblyAsync(Document doc)
    {
        // line: finished product qty to produce; BOM defines components
        foreach (var line in doc.Lines.OrderBy(l => l.LineNo))
        {
            var components = await db.BomComponents
                .Where(b => b.ProductId == line.ProductId)
                .ToListAsync();
            if (components.Count == 0)
                throw new InvalidOperationException($"Для товару немає специфікації комплектації (BOM).");

            decimal totalCost = 0;
            foreach (var c in components)
            {
                var need = c.Quantity * line.Quantity;
                var fakeLine = new DocumentLine
                {
                    Id = Guid.NewGuid(),
                    ProductId = c.ComponentProductId,
                    Quantity = need,
                    DocumentId = doc.Id
                };
                var cost = await MoveOutAsync(doc.WarehouseId, doc, fakeLine, checkReserved: true);
                totalCost += cost * need;
            }

            var unitCost = line.Quantity > 0 ? totalCost / line.Quantity : 0;
            line.PurchasePrice = unitCost;
            await MoveInAsync(doc.WarehouseId, doc, line, unitCost);
        }
    }

    private async Task ApplyRevaluationAsync(DocumentLine line)
    {
        var product = await db.Products.FindAsync(line.ProductId)
            ?? throw new InvalidOperationException("Товар не знайдено для переоцінки.");
        product.RetailPrice = line.Price;
        product.UpdatedAt = DateTime.UtcNow;
    }

    private async Task MoveInAsync(Guid warehouseId, Document doc, DocumentLine line, decimal unitCost)
    {
        var balance = await GetOrCreateBalanceAsync(warehouseId, line.ProductId);
        var oldQty = balance.Quantity;
        var newQty = oldQty + line.Quantity;
        if (newQty > 0)
        {
            balance.AvgPurchasePrice = oldQty <= 0
                ? unitCost
                : ((balance.AvgPurchasePrice * oldQty) + (unitCost * line.Quantity)) / newQty;
        }
        balance.Quantity = newQty;
        balance.UpdatedAt = DateTime.UtcNow;

        db.StockMovements.Add(new StockMovement
        {
            WarehouseId = warehouseId,
            ProductId = line.ProductId,
            DocumentId = doc.Id,
            DocumentLineId = line.Id == Guid.Empty ? null : line.Id,
            Kind = StockMovementKind.In,
            Quantity = line.Quantity,
            UnitCost = unitCost,
            OccurredAt = doc.PostedAt ?? DateTime.UtcNow
        });
    }

    private async Task<decimal> MoveOutAsync(Guid warehouseId, Document doc, DocumentLine line, bool checkReserved)
    {
        var balance = await GetOrCreateBalanceAsync(warehouseId, line.ProductId);
        var available = checkReserved ? balance.Quantity - balance.ReservedQuantity : balance.Quantity;
        if (available < line.Quantity && !AllowNegativeStock)
        {
            var name = await db.Products.AsNoTracking()
                .Where(p => p.Id == line.ProductId)
                .Select(p => p.Name)
                .FirstOrDefaultAsync() ?? line.ProductId.ToString();
            throw new InvalidOperationException(
                $"Недостатньо «{name}» на складі. Потрібно {line.Quantity:0.###}, доступно {available:0.###}.");
        }

        var unitCost = balance.AvgPurchasePrice > 0
            ? balance.AvgPurchasePrice
            : (line.PurchasePrice > 0 ? line.PurchasePrice : line.Price);
        balance.Quantity -= line.Quantity;
        if (!AllowNegativeStock && balance.Quantity < 0)
            balance.Quantity = 0; // safety clamp (should not hit if check above works)
        balance.UpdatedAt = DateTime.UtcNow;
        line.PurchasePrice = unitCost;

        db.StockMovements.Add(new StockMovement
        {
            WarehouseId = warehouseId,
            ProductId = line.ProductId,
            DocumentId = doc.Id,
            DocumentLineId = line.Id == Guid.Empty ? null : line.Id,
            Kind = StockMovementKind.Out,
            Quantity = line.Quantity,
            UnitCost = unitCost,
            OccurredAt = doc.PostedAt ?? DateTime.UtcNow
        });
        return unitCost;
    }

    private async Task AdjustToAsync(Document doc, DocumentLine line)
    {
        var balance = await GetOrCreateBalanceAsync(doc.WarehouseId, line.ProductId);
        var delta = line.Quantity - balance.Quantity;
        if (delta == 0) return;

        balance.Quantity = line.Quantity;
        balance.UpdatedAt = DateTime.UtcNow;

        db.StockMovements.Add(new StockMovement
        {
            WarehouseId = doc.WarehouseId,
            ProductId = line.ProductId,
            DocumentId = doc.Id,
            DocumentLineId = line.Id,
            Kind = StockMovementKind.Adjustment,
            Quantity = Math.Abs(delta),
            UnitCost = balance.AvgPurchasePrice,
            OccurredAt = doc.PostedAt ?? DateTime.UtcNow
        });
    }

    public async Task<decimal> GetAvgCostAsync(Guid warehouseId, Guid productId)
    {
        var balance = await db.StockBalances
            .FirstOrDefaultAsync(b => b.WarehouseId == warehouseId && b.ProductId == productId);
        return balance?.AvgPurchasePrice ?? 0;
    }

    public async Task<decimal> GetQuantityAsync(Guid warehouseId, Guid productId)
    {
        var balance = await db.StockBalances
            .FirstOrDefaultAsync(b => b.WarehouseId == warehouseId && b.ProductId == productId);
        return balance?.Quantity ?? 0;
    }

    public async Task<StockBalance> GetOrCreateBalanceAsync(Guid warehouseId, Guid productId)
    {
        StockBalance? balance = null;
        if (db.Database.CurrentTransaction is not null
            && db.Database.ProviderName?.Contains("Npgsql", StringComparison.OrdinalIgnoreCase) == true)
        {
            balance = await db.StockBalances
                .FromSqlRaw("SELECT * FROM \"StockBalances\" WHERE \"WarehouseId\" = {0} AND \"ProductId\" = {1} FOR UPDATE",
                    warehouseId, productId)
                .FirstOrDefaultAsync();
        }
        else
        {
            balance = await db.StockBalances
                .FirstOrDefaultAsync(b => b.WarehouseId == warehouseId && b.ProductId == productId);
        }
        if (balance is not null) return balance;

        balance = new StockBalance
        {
            WarehouseId = warehouseId,
            ProductId = productId,
            Quantity = 0,
            ReservedQuantity = 0,
            AvgPurchasePrice = 0
        };
        db.StockBalances.Add(balance);
        return balance;
    }

    /// <summary>Сторно: зворотні рухи по вже проведеному документу (не видаляє історію).</summary>
    public async Task ReverseDocumentAsync(Document doc)
    {
        var movements = await db.StockMovements
            .Where(m => m.DocumentId == doc.Id)
            .OrderBy(m => m.OccurredAt)
            .ToListAsync();

        if (movements.Count == 0)
        {
            // revaluation only — restore not tracked; skip
            if (doc.Type == DocumentType.Revaluation)
                return;
        }

        foreach (var m in movements)
        {
            var balance = await GetOrCreateBalanceAsync(m.WarehouseId, m.ProductId);
            switch (m.Kind)
            {
                case StockMovementKind.In:
                    if (balance.Quantity < m.Quantity)
                        throw new InvalidOperationException(
                            $"Неможливо сторнувати прихід: на складі {balance.Quantity}, треба зняти {m.Quantity}.");
                    balance.Quantity -= m.Quantity;
                    break;
                case StockMovementKind.Out:
                    balance.Quantity += m.Quantity;
                    break;
                case StockMovementKind.Reserve:
                    balance.ReservedQuantity = Math.Max(0, balance.ReservedQuantity - m.Quantity);
                    break;
                case StockMovementKind.Unreserve:
                    balance.ReservedQuantity += m.Quantity;
                    break;
                case StockMovementKind.Adjustment:
                    // reverse by opposite delta is ambiguous; apply opposite direction of last adj
                    // For inventory: original adjusted TO a value; we can't restore without book snapshot.
                    // Skip adjustment reverse — inventory storno not fully supported.
                    continue;
            }
            balance.UpdatedAt = DateTime.UtcNow;

            db.StockMovements.Add(new StockMovement
            {
                WarehouseId = m.WarehouseId,
                ProductId = m.ProductId,
                DocumentId = doc.Id,
                DocumentLineId = m.DocumentLineId,
                Kind = m.Kind switch
                {
                    StockMovementKind.In => StockMovementKind.Out,
                    StockMovementKind.Out => StockMovementKind.In,
                    StockMovementKind.Reserve => StockMovementKind.Unreserve,
                    StockMovementKind.Unreserve => StockMovementKind.Reserve,
                    _ => m.Kind
                },
                Quantity = m.Quantity,
                UnitCost = m.UnitCost,
                OccurredAt = DateTime.UtcNow
            });
        }
    }
}
