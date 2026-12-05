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

        var lines = partialLines ?? sale.Lines.Select(l => new DocumentLineInput(
            l.ProductId, l.Quantity, l.Price, l.PurchasePrice, l.DiscountPercent)).ToList();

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
            sale.PaidCash,
            sale.PaidCard,
            PostImmediately: true
        ), userId);
    }

    public async Task<DocumentDto> ReserveInvoiceAsync(Guid invoiceId, Guid userId)
    {
        var doc = await db.Documents.Include(d => d.Lines).FirstOrDefaultAsync(d => d.Id == invoiceId)
            ?? throw new InvalidOperationException("Рахунок не знайдено.");
        if (doc.Type != DocumentType.Invoice)
            throw new InvalidOperationException("Це не рахунок.");
        if (doc.Status == DocumentStatus.Posted && doc.InvoiceStage is InvoiceStage.Reserved or InvoiceStage.PartiallyShipped or InvoiceStage.Shipped)
            throw new InvalidOperationException("Рахунок уже зарезервовано/відвантажено.");

        doc.InvoiceStage = InvoiceStage.Reserved;
        if (doc.Status == DocumentStatus.Draft)
        {
            return await PostAsync(doc.Id, userId, skipFiscal: true);
        }

        await stock.ApplyDocumentAsync(doc);
        await db.SaveChangesAsync();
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
        var invoice = await db.Documents.FindAsync(invoiceId)
            ?? throw new InvalidOperationException("Рахунок не знайдено.");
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

        if (doc.Status == DocumentStatus.Draft)
        {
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
            await stock.ReverseDocumentAsync(doc);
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

        await periods.EnsureNotClosedAsync(DateTime.UtcNow);

        await using var tx = await db.Database.BeginTransactionAsync();
        try
        {
            if (doc.Type == DocumentType.Invoice)
                doc.InvoiceStage = InvoiceStage.Reserved;

            doc.Status = DocumentStatus.Posted;
            doc.PostedAt = DateTime.UtcNow;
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
                    await prro.EnsureFiscalOkOrThrowAsync(fr, isReturn: false);
                }
            }
            else if (doc.Type == DocumentType.CustomerReturn && !skipFiscal)
            {
                var fr = await prro.TryFiscalizeAsync(doc, isReturn: true);
                await prro.EnsureFiscalOkOrThrowAsync(fr, isReturn: true);
            }

            await db.SaveChangesAsync();
            await tx.CommitAsync();
        }
        catch
        {
            await tx.RollbackAsync();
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
