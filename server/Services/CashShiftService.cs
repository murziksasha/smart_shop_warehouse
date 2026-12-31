using Microsoft.EntityFrameworkCore;
using SoftForTorg.Server.Data;
using SoftForTorg.Server.Domain;

namespace SoftForTorg.Server.Services;

public record CashShiftDto(
    Guid Id,
    Guid AccountingCenterId,
    string AccountingCenterName,
    Guid OpenedByUserId,
    string OpenedByName,
    DateTime OpenedAt,
    DateTime? ClosedAt,
    decimal OpeningCash,
    decimal ClosingCash,
    bool IsOpen
);

public class CashShiftService(AppDbContext db, AuditService audit, PeriodService? periods = null)
{
    public async Task<CashShiftDto?> GetOpenAsync(Guid accountingCenterId)
    {
        var shift = await db.CashShifts
            .Include(s => s.AccountingCenter)
            .Include(s => s.OpenedByUser)
            .FirstOrDefaultAsync(s => s.AccountingCenterId == accountingCenterId && s.IsOpen);
        return shift is null ? null : Map(shift);
    }

    public async Task<CashShiftDto> OpenAsync(Guid accountingCenterId, Guid userId, decimal openingCash)
    {
        if (openingCash < 0)
            throw new InvalidOperationException("Початковий залишок не може бути від'ємним.");
        if (periods is not null)
            await periods.EnsureNotClosedAsync(DateTime.UtcNow);

        var existing = await db.CashShifts
            .FirstOrDefaultAsync(s => s.AccountingCenterId == accountingCenterId && s.IsOpen);
        if (existing is not null)
            throw new InvalidOperationException("Зміна вже відкрита.");

        var center = await db.AccountingCenters.FindAsync(accountingCenterId)
            ?? throw new InvalidOperationException("Центр обліку не знайдено.");

        var shift = new CashShift
        {
            AccountingCenterId = center.Id,
            OpenedByUserId = userId,
            OpeningCash = openingCash,
            IsOpen = true
        };
        db.CashShifts.Add(shift);
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            throw new InvalidOperationException("Зміна вже відкрита.");
        }
        await audit.LogAsync(userId, "open", "CashShift", shift.Id.ToString());

        return (await GetByIdAsync(shift.Id))!;
    }

    public async Task<CashShiftDto> CloseAsync(Guid shiftId, Guid userId, decimal closingCash)
    {
        if (closingCash < 0)
            throw new InvalidOperationException("Кінцевий залишок не може бути від'ємним.");
        if (periods is not null)
            await periods.EnsureNotClosedAsync(DateTime.UtcNow);

        var now = DateTime.UtcNow;
        var updated = await db.CashShifts
            .Where(s => s.Id == shiftId && s.IsOpen)
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.IsOpen, false)
                .SetProperty(x => x.ClosedAt, now)
                .SetProperty(x => x.ClosedByUserId, userId)
                .SetProperty(x => x.ClosingCash, closingCash));
        if (updated == 0)
        {
            var exists = await db.CashShifts.AnyAsync(s => s.Id == shiftId);
            throw new InvalidOperationException(exists ? "Зміна вже закрита." : "Зміну не знайдено.");
        }

        await audit.LogAsync(userId, "close", "CashShift", shiftId.ToString());
        return (await GetByIdAsync(shiftId))!;
    }

    public async Task<CashShiftDto?> GetByIdAsync(Guid id)
    {
        var shift = await db.CashShifts
            .Include(s => s.AccountingCenter)
            .Include(s => s.OpenedByUser)
            .FirstOrDefaultAsync(s => s.Id == id);
        return shift is null ? null : Map(shift);
    }

    private static CashShiftDto Map(CashShift s) => new(
        s.Id,
        s.AccountingCenterId,
        s.AccountingCenter?.Name ?? "",
        s.OpenedByUserId,
        s.OpenedByUser?.DisplayName ?? "",
        s.OpenedAt,
        s.ClosedAt,
        s.OpeningCash,
        s.ClosingCash,
        s.IsOpen
    );
}
