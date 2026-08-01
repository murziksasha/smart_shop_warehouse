using Microsoft.EntityFrameworkCore;
using SoftForTorg.Server.Data;
using SoftForTorg.Shared;

namespace SoftForTorg.Server.Services;

public record SalesReportRow(DateTime Day, int Checks, decimal Revenue, decimal Cost, decimal Profit, decimal Discount);
public record ProductSalesRow(Guid ProductId, string ProductName, decimal Qty, decimal Revenue, decimal Cost, decimal Profit);
public record AbcRow(Guid ProductId, string ProductName, decimal Revenue, decimal SharePercent, string Class);
public record ShiftReportDto(
    Guid ShiftId,
    DateTime OpenedAt,
    DateTime? ClosedAt,
    bool IsOpen,
    decimal OpeningCash,
    decimal SalesCash,
    decimal SalesCard,
    decimal ReturnsTotal,
    decimal Revenue,
    int SalesCount,
    int ReturnCount
);

public class ReportService(AppDbContext db)
{
    public async Task<List<SalesReportRow>> SalesByDayAsync(DateTime? from, DateTime? to)
    {
        var f = (from ?? DateTime.UtcNow.AddDays(-30)).Date;
        var t = (to ?? DateTime.UtcNow).Date.AddDays(1);

        var sales = await db.Documents
            .Include(d => d.Lines)
            .Where(d => d.Type == DocumentType.Sale && d.Status == DocumentStatus.Posted
                        && d.PostedAt >= f && d.PostedAt < t)
            .ToListAsync();

        // include invoice shipments revenue optionally later
        return sales
            .GroupBy(d => d.PostedAt!.Value.Date)
            .OrderBy(g => g.Key)
            .Select(g =>
            {
                var revenue = g.Sum(x => x.TotalAmount);
                var cost = g.SelectMany(x => x.Lines).Sum(l => l.PurchasePrice * l.Quantity);
                var discount = g.Sum(x => x.DiscountAmount);
                return new SalesReportRow(g.Key, g.Count(), revenue, cost, revenue - cost, discount);
            })
            .ToList();
    }

    public async Task<List<ProductSalesRow>> SalesByProductAsync(DateTime? from, DateTime? to, int take = 50)
    {
        var f = (from ?? DateTime.UtcNow.AddDays(-30)).Date;
        var t = (to ?? DateTime.UtcNow).Date.AddDays(1);

        var lines = await db.DocumentLines
            .Include(l => l.Product)
            .Include(l => l.Document)
            .Where(l => l.Document!.Type == DocumentType.Sale
                        && l.Document.Status == DocumentStatus.Posted
                        && l.Document.PostedAt >= f && l.Document.PostedAt < t)
            .ToListAsync();

        return lines
            .GroupBy(l => new { l.ProductId, Name = l.Product!.Name })
            .Select(g =>
            {
                var qty = g.Sum(x => x.Quantity);
                var rev = g.Sum(x => x.Amount);
                var cost = g.Sum(x => x.PurchasePrice * x.Quantity);
                return new ProductSalesRow(g.Key.ProductId, g.Key.Name, qty, rev, cost, rev - cost);
            })
            .OrderByDescending(x => x.Revenue)
            .Take(take)
            .ToList();
    }

    public async Task<List<AbcRow>> AbcAnalysisAsync(DateTime? from, DateTime? to)
    {
        var rows = await SalesByProductAsync(from, to, take: 10000);
        var total = rows.Sum(r => r.Revenue);
        if (total <= 0) return [];

        var ordered = rows.OrderByDescending(r => r.Revenue).ToList();
        decimal cum = 0;
        var result = new List<AbcRow>();
        foreach (var r in ordered)
        {
            cum += r.Revenue;
            var share = r.Revenue / total * 100m;
            var cumShare = cum / total * 100m;
            var cls = cumShare <= 80 ? "A" : cumShare <= 95 ? "B" : "C";
            // classic: A until 80% of cumulative
            result.Add(new AbcRow(r.ProductId, r.ProductName, r.Revenue, Math.Round(share, 2), cls));
        }
        return result;
    }

    public async Task<ShiftReportDto> ShiftReportAsync(Guid shiftId)
    {
        var shift = await db.CashShifts.FindAsync(shiftId)
            ?? throw new InvalidOperationException("Зміну не знайдено.");

        var docs = await db.Documents
            .Where(d => d.CashShiftId == shiftId && d.Status == DocumentStatus.Posted)
            .ToListAsync();

        var sales = docs.Where(d => d.Type == DocumentType.Sale).ToList();
        var returns = docs.Where(d => d.Type == DocumentType.CustomerReturn).ToList();

        return new ShiftReportDto(
            shift.Id,
            shift.OpenedAt,
            shift.ClosedAt,
            shift.IsOpen,
            shift.OpeningCash,
            sales.Sum(s => s.PaidCash),
            sales.Sum(s => s.PaidCard),
            returns.Sum(r => r.TotalAmount),
            sales.Sum(s => s.TotalAmount) - returns.Sum(r => r.TotalAmount),
            sales.Count,
            returns.Count
        );
    }
}
