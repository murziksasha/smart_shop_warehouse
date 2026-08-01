using Microsoft.EntityFrameworkCore;
using SoftForTorg.Server.Data;
using SoftForTorg.Server.Domain;
using SoftForTorg.Shared;

namespace SoftForTorg.Server.Services;

public class SequenceService(AppDbContext db)
{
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

        var counter = await db.SequenceCounters.FirstOrDefaultAsync(x => x.Name == key);
        if (counter is null)
        {
            counter = new SequenceCounter { Name = key, Value = 0 };
            db.SequenceCounters.Add(counter);
        }

        counter.Value++;
        await db.SaveChangesAsync();
        return $"{prefix}-{counter.Value:D6}";
    }
}
