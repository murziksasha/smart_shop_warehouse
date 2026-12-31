using Microsoft.EntityFrameworkCore;
using SoftForTorg.Server.Data;
using SoftForTorg.Server.Domain;
using SoftForTorg.Server.Hubs;
using SoftForTorg.Shared;

namespace SoftForTorg.Server.Services;

public record DocumentLineInput(
    Guid ProductId,
    decimal Quantity,
    decimal Price,
    decimal PurchasePrice = 0,
    decimal DiscountPercent = 0,
    List<string>? Serials = null,
    decimal? BookQuantity = null);

public record CreateDocumentRequest(
    DocumentType Type,
    Guid WarehouseId,
    Guid? PartnerId,
    Guid? CashShiftId,
    Guid? RelatedDocumentId,
    Guid? TargetWarehouseId,
    string? Comment,
    List<DocumentLineInput> Lines,
    decimal PaidCash = 0,
    decimal PaidCard = 0,
    decimal PaidBonus = 0,
    decimal PaidGiftCert = 0,
    string? GiftCertCode = null,
    PaymentMethod? PaymentMethod = null,
    bool PostImmediately = false,
    bool IsWholesale = false,
    bool SkipFiscal = false
);

public record DocumentDto(
    Guid Id,
    DocumentType Type,
    DocumentStatus Status,
    string Number,
    DateTime DocumentDate,
    Guid WarehouseId,
    string? WarehouseName,
    Guid? TargetWarehouseId,
    string? TargetWarehouseName,
    Guid? PartnerId,
    string? PartnerName,
    Guid? RelatedDocumentId,
    string? RelatedDocumentNumber,
    decimal TotalAmount,
    decimal DiscountAmount,
    decimal PaidCash,
    decimal PaidCard,
    decimal PaidBonus,
    decimal PaidGiftCert,
    decimal BonusEarned,
    PaymentMethod? PaymentMethod,
    InvoiceStage? InvoiceStage,
    bool IsWholesale,
    FiscalStatus FiscalStatus,
    string? FiscalFiscalNumber,
    string? Comment,
    DateTime? PostedAt,
    List<DocumentLineDto> Lines
);

public record DocumentLineDto(
    Guid Id,
    Guid ProductId,
    string ProductName,
    string? Barcode,
    decimal Quantity,
    decimal ShippedQuantity,
    decimal Price,
    decimal PurchasePrice,
    decimal DiscountPercent,
    decimal Amount,
    int LineNo,
    List<string>? Serials = null,
    decimal? BookQuantity = null
);

public class DocumentService(
    AppDbContext db,
    SequenceService sequences,
    StockService stock,
    AuditService audit,
    MarketingService marketing,
    PrroService prro,
    PeriodService periods,
    SaleSerialService saleSerials,
    IRealtimeNotifier realtime)
{
    public async Task<DocumentDto> CreateAsync(CreateDocumentRequest request, Guid userId)
    {
        if (request.Lines is null || request.Lines.Count == 0)
            throw new InvalidOperationException("Документ має містити хоча б один рядок.");

        await periods.EnsureNotClosedAsync(DateTime.UtcNow);

        var warehouse = await db.Warehouses.FindAsync(request.WarehouseId)
            ?? throw new InvalidOperationException("Склад не знайдено.");

        if (request.PaidCash < 0 || request.PaidCard < 0 || request.PaidBonus < 0 || request.PaidGiftCert < 0)
            throw new InvalidOperationException("Суми оплати не можуть бути від'ємними.");

        if (request.CashShiftId.HasValue)
        {
            var shift = await db.CashShifts.AsNoTracking().FirstOrDefaultAsync(s => s.Id == request.CashShiftId.Value)
                ?? throw new InvalidOperationException("Касову зміну не знайдено.");
            if (!shift.IsOpen)
                throw new InvalidOperationException("Касова зміна вже закрита.");
            if (shift.AccountingCenterId != warehouse.AccountingCenterId)
                throw new InvalidOperationException("Касова зміна належить іншому центру обліку.");
        }

        if (request.Type is DocumentType.Transfer or DocumentType.StoreOrder)
        {
            if (!request.TargetWarehouseId.HasValue)
                throw new InvalidOperationException("Вкажіть склад призначення.");
            if (await db.Warehouses.FindAsync(request.TargetWarehouseId.Value) is null)
                throw new InvalidOperationException("Склад призначення не знайдено.");
        }

        if (request.RelatedDocumentId.HasValue)
        {
            var related = await db.Documents.FindAsync(request.RelatedDocumentId.Value)
                ?? throw new InvalidOperationException("Пов'язаний документ не знайдено.");
            if (related.Status != DocumentStatus.Posted && request.Type != DocumentType.InvoiceShipment)
                throw new InvalidOperationException("Пов'язаний документ має бути проведеним.");
        }

        var number = await sequences.NextDocumentNumberAsync(request.Type);
        var doc = new Document
        {
            Type = request.Type,
            Status = DocumentStatus.Draft,
            Number = number,
            DocumentDate = DateTime.UtcNow,
            WarehouseId = warehouse.Id,
            TargetWarehouseId = request.TargetWarehouseId,
            PartnerId = request.PartnerId,
            CashShiftId = request.CashShiftId,
            RelatedDocumentId = request.RelatedDocumentId,
            CreatedByUserId = userId,
            Comment = request.Comment,
            PaidCash = request.PaidCash,
            PaidCard = request.PaidCard,
            PaidBonus = request.PaidBonus,
            PaidGiftCert = request.PaidGiftCert,
            PaymentMethod = request.PaymentMethod,
            IsWholesale = request.IsWholesale,
            InvoiceStage = request.Type == DocumentType.Invoice ? InvoiceStage.Draft : null
        };

        var lineNo = 1;
        decimal total = 0;
        decimal discountTotal = 0;

        foreach (var input in request.Lines)
        {
            var product = await db.Products.FindAsync(input.ProductId)
                ?? throw new InvalidOperationException($"Товар {input.ProductId} не знайдено.");

            var allowZeroQty = request.Type is DocumentType.Inventory or DocumentType.Revaluation;
            if (input.Quantity < 0 || (!allowZeroQty && input.Quantity <= 0))
                throw new InvalidOperationException($"Некоректна кількість для «{product.Name}».");
            if (input.Price < 0 || input.PurchasePrice < 0)
                throw new InvalidOperationException($"Ціна не може бути від'ємною для «{product.Name}».");
            if (input.DiscountPercent is < 0 or > 100)
                throw new InvalidOperationException($"Знижка має бути від 0 до 100% для «{product.Name}».");

            var price = input.Price;
            var discount = input.DiscountPercent;
            var qty = request.Type == DocumentType.Revaluation ? 1 : input.Quantity;
            var lineAmount = request.Type == DocumentType.Revaluation
                ? price
                : Math.Round(price * qty * (1 - discount / 100m), 2, MidpointRounding.AwayFromZero);
            var fullAmount = request.Type == DocumentType.Revaluation
                ? price
                : Math.Round(price * qty, 2, MidpointRounding.AwayFromZero);

            var purchase = input.PurchasePrice;
            if (purchase <= 0 && request.Type is DocumentType.CustomerReturn)
                purchase = await stock.GetAvgCostAsync(warehouse.Id, product.Id);
            if (purchase <= 0)
                purchase = product.PurchasePrice;

            decimal? bookQty = input.BookQuantity;
            if (request.Type == DocumentType.Inventory && bookQty is null)
                bookQty = await stock.GetQuantityAsync(warehouse.Id, product.Id);

            doc.Lines.Add(new DocumentLine
            {
                ProductId = product.Id,
                Quantity = request.Type == DocumentType.Revaluation ? 1 : input.Quantity,
                Price = price,
                PurchasePrice = purchase,
                DiscountPercent = discount,
                Amount = lineAmount,
                LineNo = lineNo++,
                SerialsJson = input.Serials is { Count: > 0 }
                    ? System.Text.Json.JsonSerializer.Serialize(input.Serials)
                    : null,
                BookQuantity = bookQty
            });

            if (request.Type is not DocumentType.Inventory and not DocumentType.Revaluation
                and not DocumentType.Transfer and not DocumentType.StoreOrder and not DocumentType.Assembly)
            {
                total += lineAmount;
                discountTotal += fullAmount - lineAmount;
            }
            else if (request.Type is DocumentType.Revaluation or DocumentType.Assembly)
            {
                total += lineAmount;
            }
        }

        if (request.Type == DocumentType.Inventory)
        {
            decimal invValue = 0;
            foreach (var line in doc.Lines)
            {
                var book = line.BookQuantity ?? await stock.GetQuantityAsync(warehouse.Id, line.ProductId);
                var avg = line.PurchasePrice > 0 ? line.PurchasePrice : await stock.GetAvgCostAsync(warehouse.Id, line.ProductId);
                invValue += (line.Quantity - book) * avg;
            }
            doc.TotalAmount = Math.Round(invValue, 2, MidpointRounding.AwayFromZero);
        }
        else if (request.Type is DocumentType.Transfer or DocumentType.StoreOrder)
        {
            doc.TotalAmount = 0;
        }
        else
        {
            doc.TotalAmount = total;
            doc.DiscountAmount = discountTotal;
        }

        // store gift code in comment marker if needed; redeem on post
        if (!string.IsNullOrWhiteSpace(request.GiftCertCode) && request.PaidGiftCert > 0)
            doc.Comment = $"{doc.Comment}|GC:{request.GiftCertCode}:{request.PaidGiftCert}".Trim('|');

        db.Documents.Add(doc);
        await db.SaveChangesAsync();
        await audit.LogAsync(userId, "create", "Document", doc.Id.ToString(), $"{doc.Type} {doc.Number}");

        if (request.PostImmediately)
            return await PostAsync(doc.Id, userId, request.SkipFiscal, request.PaidBonus, request.GiftCertCode, request.PaidGiftCert);

        return await GetAsync(doc.Id) ?? throw new InvalidOperationException("Документ не створено.");
    }

    public async Task<DocumentDto> CreateReturnFromSaleAsync(
        Guid saleId,
        Guid userId,
        Guid? cashShiftId,
        List<DocumentLineInput>? partialLines = null,
        string? reason = null)
    {
        var sale = await db.Documents
            .Include(d => d.Lines).ThenInclude(l => l.Product)
            .FirstOrDefaultAsync(d => d.Id == saleId)
            ?? throw new InvalidOperationException("Реалізацію не знайдено.");

        if (sale.Type != DocumentType.Sale || sale.Status != DocumentStatus.Posted)
            throw new InvalidOperationException("Повернення можливе лише з проведеної реалізації.");

        var prevReturns = await db.Documents.AsNoTracking()
            .Include(d => d.Lines)
            .Where(d => d.RelatedDocumentId == saleId
                        && d.Type == DocumentType.CustomerReturn
                        && d.Status != DocumentStatus.Cancelled)
            .ToListAsync();

        var soldByProd = sale.Lines
            .GroupBy(l => l.ProductId)
            .ToDictionary(g => g.Key, g => g.Sum(x => x.Quantity));
        var returnedByProd = prevReturns
            .SelectMany(r => r.Lines)
            .GroupBy(l => l.ProductId)
            .ToDictionary(g => g.Key, g => g.Sum(x => x.Quantity));

        static List<string> ParseSerialsJson(string? json)
        {
            if (string.IsNullOrWhiteSpace(json)) return [];
            try { return System.Text.Json.JsonSerializer.Deserialize<List<string>>(json) ?? []; }
            catch { return []; }
        }

        var returnedSerials = prevReturns
            .SelectMany(r => r.Lines)
            .SelectMany(l => ParseSerialsJson(l.SerialsJson))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        List<DocumentLineInput> lines;
        if (partialLines is null || partialLines.Count == 0)
        {
            lines = [];
            foreach (var l in sale.Lines)
            {
                var sold = soldByProd.GetValueOrDefault(l.ProductId, 0m);
                var prev = returnedByProd.GetValueOrDefault(l.ProductId, 0m);
                var avail = sold - prev;
                if (avail <= 0) continue;
                var takeQty = Math.Min(l.Quantity, avail);
                returnedByProd[l.ProductId] = prev + takeQty;
                var serials = ParseSerialsJson(l.SerialsJson)
                    .Where(s => !returnedSerials.Contains(s))
                    .Take((int)Math.Ceiling(takeQty))
                    .ToList();
                foreach (var s in serials) returnedSerials.Add(s);
                lines.Add(new DocumentLineInput(
                    l.ProductId, takeQty, l.Price, l.PurchasePrice, l.DiscountPercent,
                    serials.Count > 0 ? serials : null));
            }
            if (lines.Count == 0)
                throw new InvalidOperationException("Усі позиції цієї реалізації вже повернено.");
        }
        else
        {
            var requestedByProd = new Dictionary<Guid, decimal>();
            lines = [];
            foreach (var p in partialLines)
            {
                if (p.Quantity <= 0)
                    throw new InvalidOperationException("Кількість для повернення має бути > 0.");
                var orig = sale.Lines.FirstOrDefault(l => l.ProductId == p.ProductId)
                    ?? throw new InvalidOperationException("Товар відсутній у вихідній реалізації.");
                var sold = soldByProd.GetValueOrDefault(p.ProductId, 0m);
                var prev = returnedByProd.GetValueOrDefault(p.ProductId, 0m);
                var reqSum = requestedByProd.GetValueOrDefault(p.ProductId, 0m) + p.Quantity;
                if (prev + reqSum > sold + 0.0001m)
                    throw new InvalidOperationException($"Перевищено залишок до повернення по «{orig.Product?.Name ?? p.ProductId.ToString()}».");
                requestedByProd[p.ProductId] = reqSum;

                var serials = p.Serials;
                if ((serials is null || serials.Count == 0) && orig.Product?.RequiresSerial == true)
                {
                    serials = ParseSerialsJson(orig.SerialsJson)
                        .Where(s => !returnedSerials.Contains(s))
                        .Take((int)Math.Ceiling(p.Quantity))
                        .ToList();
                    foreach (var s in serials) returnedSerials.Add(s);
                }
                lines.Add(new DocumentLineInput(
                    p.ProductId,
                    p.Quantity,
                    p.Price > 0 ? p.Price : orig.Price,
                    orig.PurchasePrice,
                    p.DiscountPercent != 0 ? p.DiscountPercent : orig.DiscountPercent,
                    serials));
            }
        }

        var returnTotal = lines.Sum(l => Math.Round(l.Price * l.Quantity * (1 - l.DiscountPercent / 100m), 2, MidpointRounding.AwayFromZero));
        var saleNetCash = Math.Min(sale.PaidCash, Math.Max(0m, sale.TotalAmount - sale.PaidCard - sale.PaidBonus - sale.PaidGiftCert));
        var ratio = sale.TotalAmount > 0 ? Math.Min(1m, returnTotal / sale.TotalAmount) : 1m;
        var retCash = Math.Round(saleNetCash * ratio, 2, MidpointRounding.AwayFromZero);
        var retCard = Math.Round(sale.PaidCard * ratio, 2, MidpointRounding.AwayFromZero);
        if (retCash + retCard > returnTotal)
            retCash = Math.Max(0m, returnTotal - retCard);

        var comment = $"Повернення по {sale.Number}";
        if (!string.IsNullOrWhiteSpace(reason))
            comment = $"{comment} · {reason.Trim()}";

        return await CreateAsync(new CreateDocumentRequest(
            DocumentType.CustomerReturn,
            sale.WarehouseId,
            sale.PartnerId,
            cashShiftId,
            sale.Id,
            null,
            comment,
            lines,
            retCash,
            retCard,
            PostImmediately: true
        ), userId);
    }

    public async Task<DocumentDto> ReserveInvoiceAsync(Guid invoiceId, Guid userId)
    {
        var doc = await db.Documents.Include(d => d.Lines).FirstOrDefaultAsync(d => d.Id == invoiceId)
            ?? throw new InvalidOperationException("Рахунок не знайдено.");
        if (doc.Type != DocumentType.Invoice)
            throw new InvalidOperationException("Це не рахунок.");
        if (doc.Status == DocumentStatus.Cancelled)
            throw new InvalidOperationException("Скасований рахунок не можна зарезервувати.");
        if (doc.Status == DocumentStatus.Posted && doc.InvoiceStage is InvoiceStage.Reserved or InvoiceStage.PartiallyShipped or InvoiceStage.Shipped)
            throw new InvalidOperationException("Рахунок уже зарезервовано/відвантажено.");

        await periods.EnsureNotClosedAsync(doc.DocumentDate);
        await periods.EnsureNotClosedAsync(DateTime.UtcNow);

        doc.InvoiceStage = InvoiceStage.Reserved;
        if (doc.Status == DocumentStatus.Draft)
        {
            return await PostAsync(doc.Id, userId, skipFiscal: true);
        }

        await using var tx = await db.Database.BeginTransactionAsync();
        try
        {
            await stock.ApplyDocumentAsync(doc);
            await db.SaveChangesAsync();
            await tx.CommitAsync();
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
        await audit.LogAsync(userId, "reserve", "Document", doc.Id.ToString(), doc.Number);
        return (await GetAsync(doc.Id))!;
    }

    public async Task<DocumentDto> ShipInvoiceAsync(Guid invoiceId, Guid userId, List<DocumentLineInput>? lines = null)
    {
        var invoice = await db.Documents.Include(d => d.Lines)
            .FirstOrDefaultAsync(d => d.Id == invoiceId)
            ?? throw new InvalidOperationException("Рахунок не знайдено.");
        if (invoice.Type != DocumentType.Invoice || invoice.Status != DocumentStatus.Posted)
            throw new InvalidOperationException("Рахунок має бути зарезервованим (проведеним).");
        if (invoice.InvoiceStage is not (InvoiceStage.Reserved or InvoiceStage.PartiallyShipped))
            throw new InvalidOperationException("Некоректний етап рахунку для відвантаження.");

        var shipLines = lines ?? invoice.Lines
            .Where(l => l.Quantity > l.ShippedQuantity)
            .Select(l => new DocumentLineInput(l.ProductId, l.Quantity - l.ShippedQuantity, l.Price, l.PurchasePrice, l.DiscountPercent))
            .ToList();

        return await CreateAsync(new CreateDocumentRequest(
            DocumentType.InvoiceShipment,
            invoice.WarehouseId,
            invoice.PartnerId,
            null,
            invoice.Id,
            null,
            $"Відвантаження по {invoice.Number}",
            shipLines,
            PostImmediately: true,
            IsWholesale: invoice.IsWholesale,
            SkipFiscal: true
        ), userId);
    }

    public async Task<DocumentDto> MarkInvoicePaidAsync(Guid invoiceId, Guid userId, decimal paidCash, decimal paidCard)
    {
        if (paidCash < 0 || paidCard < 0 || (paidCash == 0 && paidCard == 0))
            throw new InvalidOperationException("Сума оплати має бути > 0.");
        var invoice = await db.Documents.FindAsync(invoiceId)
            ?? throw new InvalidOperationException("Рахунок не знайдено.");
        if (invoice.Type != DocumentType.Invoice || invoice.Status != DocumentStatus.Posted)
            throw new InvalidOperationException("Оплатити можна лише проведений рахунок.");
        if (invoice.InvoiceStage == InvoiceStage.Cancelled)
            throw new InvalidOperationException("Рахунок скасовано.");
        await periods.EnsureNotClosedAsync(DateTime.UtcNow);
        invoice.PaidCash += paidCash;
        invoice.PaidCard += paidCard;
        var paid = invoice.PaidCash + invoice.PaidCard + invoice.PaidBonus + invoice.PaidGiftCert;
        if (paid >= invoice.TotalAmount)
            invoice.InvoiceStage = InvoiceStage.Paid;
        await db.SaveChangesAsync();
        await audit.LogAsync(userId, "pay", "Document", invoice.Id.ToString(), $"paid={paid}");
        return (await GetAsync(invoice.Id))!;
    }

    /// <summary>Скасування/сторно проведеного документа (зворотні складські рухи).</summary>
    public async Task<DocumentDto> CancelAsync(Guid documentId, Guid userId, string? reason = null)
    {
        var doc = await db.Documents.Include(d => d.Lines)
            .FirstOrDefaultAsync(d => d.Id == documentId)
            ?? throw new InvalidOperationException("Документ не знайдено.");

        if (doc.Status == DocumentStatus.Cancelled)
            throw new InvalidOperationException("Документ уже скасовано.");

        await periods.EnsureNotClosedAsync(doc.PostedAt ?? doc.DocumentDate);
        await periods.EnsureNotClosedAsync(DateTime.UtcNow);

        if (doc.Status == DocumentStatus.Draft)
        {
            var claimedDraft = await db.Documents
                .Where(d => d.Id == documentId && d.Status == DocumentStatus.Draft)
                .ExecuteUpdateAsync(s => s.SetProperty(d => d.Status, DocumentStatus.Cancelled));
            if (claimedDraft == 0)
                throw new InvalidOperationException("Документ уже змінено.");
            doc.Status = DocumentStatus.Cancelled;
            doc.Comment = $"{doc.Comment} | Скасовано: {reason}".Trim(' ', '|');
            await db.SaveChangesAsync();
            await audit.LogAsync(userId, "cancel_draft", "Document", doc.Id.ToString(), reason);
            return (await GetAsync(doc.Id))!;
        }

        if (doc.Type is DocumentType.Inventory or DocumentType.Revaluation)
            throw new InvalidOperationException("Сторно інвентаризації/переоцінки не підтримується — зробіть коригуючий документ.");

        if (doc.Type == DocumentType.Invoice && doc.InvoiceStage is InvoiceStage.PartiallyShipped or InvoiceStage.Shipped or InvoiceStage.Paid)
            throw new InvalidOperationException("Рахунок уже відвантажено/оплачено — скасуйте відвантаження окремо.");

        await using var tx = await db.Database.BeginTransactionAsync();
        try
        {
            var claimed = await db.Documents
                .Where(d => d.Id == documentId && d.Status == DocumentStatus.Posted)
                .ExecuteUpdateAsync(s => s.SetProperty(d => d.Status, DocumentStatus.Cancelled));
            if (claimed == 0)
                throw new InvalidOperationException("Документ уже скасовано або змінено.");

            await stock.ReverseDocumentAsync(doc);

            if (doc.PartnerId.HasValue && (doc.BonusEarned > 0 || doc.PaidBonus > 0))
            {
                var partner = await db.Partners.FindAsync(doc.PartnerId.Value);
                if (partner is not null)
                {
                    if (doc.BonusEarned > 0)
                    {
                        partner.BonusBalance = Math.Max(0m, partner.BonusBalance - doc.BonusEarned);
                        db.BonusLedgers.Add(new BonusLedger
                        {
                            PartnerId = partner.Id,
                            DocumentId = doc.Id,
                            Amount = -doc.BonusEarned,
                            Reason = $"Сторно нарахування по {doc.Number}"
                        });
                    }
                    if (doc.PaidBonus > 0)
                    {
                        partner.BonusBalance += doc.PaidBonus;
                        db.BonusLedgers.Add(new BonusLedger
                        {
                            PartnerId = partner.Id,
                            DocumentId = doc.Id,
                            Amount = doc.PaidBonus,
                            Reason = $"Повернення списаних бонусів по {doc.Number}"
                        });
                    }
                }
            }

            if (doc.PaidGiftCert > 0 && !string.IsNullOrWhiteSpace(doc.Comment))
            {
                var m = System.Text.RegularExpressions.Regex.Match(doc.Comment, @"\|?GC:([^:|]+):");
                if (m.Success)
                {
                    var cert = await db.GiftCertificates.FirstOrDefaultAsync(c => c.Code == m.Groups[1].Value);
                    if (cert is not null)
                    {
                        cert.Balance += doc.PaidGiftCert;
                        if (cert.Balance > 0 && cert.Status == GiftCertStatus.Redeemed)
                            cert.Status = GiftCertStatus.Active;
                    }
                }
            }

            if (doc.Type == DocumentType.Sale)
            {
                var soldSerials = await db.SerialNumbers.Where(s => s.SaleDocumentId == doc.Id).ToListAsync();
                foreach (var sn in soldSerials)
                {
                    sn.Status = SerialStatus.InStock;
                    sn.SoldAt = null;
                    sn.SaleDocumentId = null;
                }
                if (doc.FiscalStatus == FiscalStatus.Fiscalized)
                {
                    var fr = await prro.TryFiscalizeAsync(doc, isReturn: true);
                    await prro.EnsureFiscalOkOrThrowAsync(fr, isReturn: true);
                }
            }

            if (doc.Type == DocumentType.InvoiceShipment && doc.RelatedDocumentId.HasValue)
            {
                var inv = await db.Documents.Include(d => d.Lines)
                    .FirstOrDefaultAsync(d => d.Id == doc.RelatedDocumentId.Value);
                if (inv is not null)
                {
                    foreach (var line in doc.Lines)
                    {
                        var invLine = inv.Lines.FirstOrDefault(l => l.ProductId == line.ProductId);
                        if (invLine is not null)
                            invLine.ShippedQuantity = Math.Max(0m, invLine.ShippedQuantity - line.Quantity);
                    }
                    var allShipped = inv.Lines.All(l => l.ShippedQuantity >= l.Quantity);
                    var anyShipped = inv.Lines.Any(l => l.ShippedQuantity > 0);
                    inv.InvoiceStage = allShipped ? InvoiceStage.Shipped
                        : anyShipped ? InvoiceStage.PartiallyShipped
                        : InvoiceStage.Reserved;
                }
            }

            doc.Status = DocumentStatus.Cancelled;
            if (doc.Type == DocumentType.Invoice)
                doc.InvoiceStage = InvoiceStage.Cancelled;
            doc.Comment = $"{doc.Comment} | Сторно {DateTime.UtcNow:dd.MM.yyyy HH:mm}: {reason}".Trim(' ', '|');
            await db.SaveChangesAsync();
            await tx.CommitAsync();
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }

        await audit.LogAsync(userId, "storno", "Document", doc.Id.ToString(), reason);
        await realtime.NotifyStockChangedAsync(
            doc.WarehouseId,
            $"{doc.Type} {doc.Number} сторновано",
            doc.TargetWarehouseId,
            doc.Number,
            (int)doc.Type,
            "cancelled");
        await realtime.NotifyDocumentAsync("cancelled", doc.Id, doc.Number, (int)DocumentStatus.Cancelled);
        return (await GetAsync(doc.Id))!;
    }

    public async Task<DocumentDto> PostAsync(
        Guid documentId,
        Guid userId,
        bool skipFiscal = false,
        decimal paidBonus = 0,
        string? giftCertCode = null,
        decimal paidGiftCert = 0)
    {
        var doc = await db.Documents
            .Include(d => d.Lines)
            .FirstOrDefaultAsync(d => d.Id == documentId)
            ?? throw new InvalidOperationException("Документ не знайдено.");

        if (doc.Status != DocumentStatus.Draft)
            throw new InvalidOperationException("Провести можна лише чернетку.");

        if (doc.Type == DocumentType.Sale)
        {
            var effectiveBonus = Math.Max(doc.PaidBonus, paidBonus);
            var effectiveGift = Math.Max(doc.PaidGiftCert, paidGiftCert);
            var totalPaid = doc.PaidCash + doc.PaidCard + effectiveBonus + effectiveGift;
            if (doc.TotalAmount > 0 && totalPaid + 0.01m < doc.TotalAmount)
                throw new InvalidOperationException("Сума оплати менша за суму чека.");
        }

        await periods.EnsureNotClosedAsync(doc.DocumentDate);
        await periods.EnsureNotClosedAsync(DateTime.UtcNow);

        FiscalReceipt? failedFiscal = null;
        var now = DateTime.UtcNow;
        await using var tx = await db.Database.BeginTransactionAsync();
        try
        {
            var claimed = await db.Documents
                .Where(d => d.Id == documentId && d.Status == DocumentStatus.Draft)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(d => d.Status, DocumentStatus.Posted)
                    .SetProperty(d => d.PostedAt, now)
                    .SetProperty(d => d.PostedByUserId, userId));
            if (claimed == 0)
                throw new InvalidOperationException("Документ уже проведено або скасовано.");

            if (doc.Type == DocumentType.Invoice)
                doc.InvoiceStage = InvoiceStage.Reserved;

            doc.Status = DocumentStatus.Posted;
            doc.PostedAt = now;
            doc.PostedByUserId = userId;

            if (paidBonus > 0)
                await marketing.SpendBonusesAsync(doc, paidBonus);

            if (paidGiftCert > 0 && !string.IsNullOrWhiteSpace(giftCertCode))
            {
                await marketing.RedeemCertificateAsync(giftCertCode, paidGiftCert, doc.Id);
                doc.PaidGiftCert = paidGiftCert;
            }

            await stock.ApplyDocumentAsync(doc);
            await saleSerials.ValidateAndMarkSoldAsync(doc);

            if (doc.Type == DocumentType.Sale)
            {
                await marketing.AccrueBonusesAsync(doc);
                if (!skipFiscal)
                {
                    var fr = await prro.TryFiscalizeAsync(doc, isReturn: false);
                    failedFiscal = fr;
                    await prro.EnsureFiscalOkOrThrowAsync(fr, isReturn: false);
                }
            }
            else if (doc.Type == DocumentType.CustomerReturn && !skipFiscal)
            {
                var fr = await prro.TryFiscalizeAsync(doc, isReturn: true);
                failedFiscal = fr;
                await prro.EnsureFiscalOkOrThrowAsync(fr, isReturn: true);
            }

            await db.SaveChangesAsync();
            await tx.CommitAsync();
        }
        catch
        {
            await tx.RollbackAsync();
            if (failedFiscal?.Status == FiscalStatus.Failed)
                await prro.PersistFailedReceiptAfterRollbackAsync(failedFiscal);
            throw;
        }

        await audit.LogAsync(userId, "post", "Document", doc.Id.ToString(), $"{doc.Type} {doc.Number}");
        await realtime.NotifyStockChangedAsync(
            doc.WarehouseId,
            $"{doc.Type} {doc.Number} проведено",
            doc.TargetWarehouseId,
            doc.Number,
            (int)doc.Type,
            "posted");
        await realtime.NotifyDocumentAsync("posted", doc.Id, doc.Number, (int)DocumentStatus.Posted);
        return await GetAsync(doc.Id) ?? throw new InvalidOperationException("Документ не знайдено після проведення.");
    }

    public async Task<DocumentDto?> GetAsync(Guid id)
    {
        var doc = await db.Documents
            .Include(d => d.Lines).ThenInclude(l => l.Product)
            .Include(d => d.Partner)
            .Include(d => d.RelatedDocument)
            .Include(d => d.Warehouse)
            .Include(d => d.TargetWarehouse)
            .FirstOrDefaultAsync(d => d.Id == id);
        return doc is null ? null : Map(doc);
    }

    public async Task<List<DocumentDto>> ListAsync(DocumentType? type, int take = 100)
    {
        var q = BaseListQuery(type, null);
        var items = await q.OrderByDescending(d => d.DocumentDate).Take(Math.Clamp(take, 1, 500)).ToListAsync();
        return items.Select(Map).ToList();
    }

    /// <summary>Wave 29: server page for journal (skip/take/total + status). Wave 44: +q search.</summary>
    public async Task<object> ListPageAsync(DocumentType? type, DocumentStatus? status, int skip, int take, string? search = null)
    {
        skip = Math.Max(0, skip);
        take = Math.Clamp(take, 1, 100);
        var q = BaseListQuery(type, status, search);
        var total = await q.CountAsync();
        var items = await q.OrderByDescending(d => d.DocumentDate).Skip(skip).Take(take).ToListAsync();
        return new { items = items.Select(Map).ToList(), total, skip, take };
    }

    private IQueryable<Document> BaseListQuery(DocumentType? type, DocumentStatus? status, string? search = null)
    {
        var q = db.Documents
            .Include(d => d.Lines).ThenInclude(l => l.Product)
            .Include(d => d.Partner)
            .Include(d => d.RelatedDocument)
            .Include(d => d.Warehouse)
            .Include(d => d.TargetWarehouse)
            .AsQueryable();

        if (type.HasValue)
            q = q.Where(d => d.Type == type);
        if (status.HasValue)
            q = q.Where(d => d.Status == status);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            q = q.Where(d =>
                d.Number.Contains(term) ||
                (d.FiscalFiscalNumber != null && d.FiscalFiscalNumber.Contains(term)) ||
                (d.Comment != null && d.Comment.Contains(term)) ||
                (d.Partner != null && d.Partner.Name.Contains(term)) ||
                (d.RelatedDocument != null && d.RelatedDocument.Number.Contains(term)));
        }
        return q;
    }

    private static DocumentDto Map(Document d) => new(
        d.Id,
        d.Type,
        d.Status,
        d.Number,
        d.DocumentDate,
        d.WarehouseId,
        d.Warehouse?.Name,
        d.TargetWarehouseId,
        d.TargetWarehouse?.Name,
        d.PartnerId,
        d.Partner?.Name,
        d.RelatedDocumentId,
        d.RelatedDocument?.Number,
        d.TotalAmount,
        d.DiscountAmount,
        d.PaidCash,
        d.PaidCard,
        d.PaidBonus,
        d.PaidGiftCert,
        d.BonusEarned,
        d.PaymentMethod,
        d.InvoiceStage,
        d.IsWholesale,
        d.FiscalStatus,
        d.FiscalFiscalNumber,
        d.Comment,
        d.PostedAt,
        d.Lines.OrderBy(l => l.LineNo).Select(l => new DocumentLineDto(
            l.Id,
            l.ProductId,
            l.Product?.Name ?? "",
            l.Product?.Barcode,
            l.Quantity,
            l.ShippedQuantity,
            l.Price,
            l.PurchasePrice,
            l.DiscountPercent,
            l.Amount,
            l.LineNo,
            string.IsNullOrWhiteSpace(l.SerialsJson)
                ? null
                : System.Text.Json.JsonSerializer.Deserialize<List<string>>(l.SerialsJson),
            l.BookQuantity
        )).ToList()
    );
}
