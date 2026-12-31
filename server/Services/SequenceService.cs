using Microsoft.EntityFrameworkCore;
using SoftForTorg.Server.Data;
using SoftForTorg.Server.Domain;
using SoftForTorg.Shared;

namespace SoftForTorg.Server.Services;

public record SequenceStatusDto(string Key, string Prefix, long Current, string NextPreview);

public class SequenceService(AppDbContext db)
{
    /// <summary>Wave 44: peek counters without incrementing.</summary>
    public async Task<List<SequenceStatusDto>> ListStatusAsync()
    {
        var known = new (string Key, string Prefix, string Label)[]
        {
            ("doc.receipt", "ПР", "Прихід"),
            ("doc.sale", "РЛ", "Реалізація"),
            ("doc.return", "ПВ", "Повернення"),
            ("doc.writeoff", "СП", "Списання"),
            ("doc.inventory", "ІН", "Інвентаризація"),
            ("doc.supreturn", "ПП", "Повернення постачальнику"),
            ("doc.reval", "ПО", "Переоцінка"),
            ("doc.transfer", "ПЕ", "Переміщення"),
            ("doc.invoice", "РХ", "Рахунок"),
            ("doc.invship", "ВД", "Відвантаження"),
            ("doc.storeord", "ЗТ", "Замовлення"),
            ("doc.assembly", "КМ", "Комплектація"),
            ("doc.prodact", "ВА", "Виробництво"),
            ("doc.repair", "СР", "Ремонт"),
            ("doc.tax", "ПН", "Податкова"),
        };

        var counters = await db.SequenceCounters.AsNoTracking().ToListAsync();
        var map = counters.ToDictionary(c => c.Name, c => c.Value);

        return known.Select(k =>
        {
            map.TryGetValue(k.Key, out var cur);
            var next = cur + 1;
            return new SequenceStatusDto(k.Key, k.Prefix, cur, $"{k.Prefix}-{next:D6}");
        }).ToList();
    }

    public async Task<string> NextDocumentNumberAsync(DocumentType type)
    {
        var key = type switch
        {
            DocumentType.Receipt => "doc.receipt",
            DocumentType.Sale => "doc.sale",
            DocumentType.CustomerReturn => "doc.return",
            DocumentType.WriteOff => "doc.writeoff",
            DocumentType.Inventory => "doc.inventory",
            DocumentType.SupplierReturn => "doc.supreturn",
            DocumentType.Revaluation => "doc.reval",
            DocumentType.Transfer => "doc.transfer",
            DocumentType.Invoice => "doc.invoice",
            DocumentType.InvoiceShipment => "doc.invship",
            DocumentType.StoreOrder => "doc.storeord",
            DocumentType.Assembly => "doc.assembly",
            DocumentType.ProductionAct => "doc.prodact",
            DocumentType.Repair => "doc.repair",
            DocumentType.TaxInvoice => "doc.tax",
            _ => "doc.other"
        };

        var prefix = type switch
        {
            DocumentType.Receipt => "ПР",
            DocumentType.Sale => "РЛ",
            DocumentType.CustomerReturn => "ПВ",
            DocumentType.WriteOff => "СП",
            DocumentType.Inventory => "ІН",
            DocumentType.SupplierReturn => "ПП",
            DocumentType.Revaluation => "ПО",
            DocumentType.Transfer => "ПЕ",
            DocumentType.Invoice => "РХ",
            DocumentType.InvoiceShipment => "ВД",
            DocumentType.StoreOrder => "ЗТ",
            DocumentType.Assembly => "КМ",
            DocumentType.ProductionAct => "ВА",
            DocumentType.Repair => "СР",
            DocumentType.TaxInvoice => "ПН",
            _ => "ДОК"
        };

        var affected = await db.SequenceCounters
            .Where(x => x.Name == key)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Value, x => x.Value + 1));

        if (affected == 0)
        {
            db.SequenceCounters.Add(new SequenceCounter { Name = key, Value = 1 });
            try
            {
                await db.SaveChangesAsync();
                return $"{prefix}-{1:D6}";
            }
            catch (DbUpdateException)
            {
                db.ChangeTracker.Clear();
                await db.SequenceCounters
                    .Where(x => x.Name == key)
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.Value, x => x.Value + 1));
            }
        }

        var nextVal = await db.SequenceCounters.AsNoTracking()
            .Where(x => x.Name == key)
            .Select(x => x.Value)
            .FirstAsync();
        return $"{prefix}-{nextVal:D6}";
    }
}
