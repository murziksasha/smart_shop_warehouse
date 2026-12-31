using Microsoft.EntityFrameworkCore;
using SoftForTorg.Server.Data;
using SoftForTorg.Server.Domain;
using SoftForTorg.Shared;

namespace SoftForTorg.Server.Services;

public class MarketingService(AppDbContext db)
{
    public async Task<decimal> GetBonusPercentAsync()
    {
        var s = await db.PrroSettings.FirstOrDefaultAsync();
        return s?.BonusPercent ?? 1m;
    }

    public async Task AccrueBonusesAsync(Document sale)
    {
        if (!sale.PartnerId.HasValue || sale.TotalAmount <= 0) return;
        var pct = await GetBonusPercentAsync();
        if (pct <= 0) return;

        var amount = Math.Round(sale.TotalAmount * pct / 100m, 2, MidpointRounding.AwayFromZero);
        if (amount <= 0) return;

        var partnerId = sale.PartnerId.Value;
        var updated = await db.Partners
            .Where(p => p.Id == partnerId)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.BonusBalance, p => p.BonusBalance + amount));
        if (updated == 0) return;

        var tracked = db.ChangeTracker.Entries<Partner>().FirstOrDefault(e => e.Entity.Id == partnerId);
        if (tracked is not null) await tracked.ReloadAsync();

        sale.BonusEarned = amount;
        db.BonusLedgers.Add(new BonusLedger
        {
            PartnerId = partnerId,
            DocumentId = sale.Id,
            Amount = amount,
            Reason = $"Нарахування {pct}% з {sale.Number}"
        });
    }

    public async Task SpendBonusesAsync(Document sale, decimal amount)
    {
        if (amount <= 0 || !sale.PartnerId.HasValue) return;
        var partnerId = sale.PartnerId.Value;
        var updated = await db.Partners
            .Where(p => p.Id == partnerId && p.BonusBalance >= amount)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.BonusBalance, p => p.BonusBalance - amount));
        if (updated == 0)
        {
            var exists = await db.Partners.AnyAsync(p => p.Id == partnerId);
            throw new InvalidOperationException(exists ? "Недостатньо бонусів." : "Клієнт не знайдено.");
        }

        var tracked = db.ChangeTracker.Entries<Partner>().FirstOrDefault(e => e.Entity.Id == partnerId);
        if (tracked is not null) await tracked.ReloadAsync();

        sale.PaidBonus = amount;
        db.BonusLedgers.Add(new BonusLedger
        {
            PartnerId = partnerId,
            DocumentId = sale.Id,
            Amount = -amount,
            Reason = $"Списання бонусів по {sale.Number}"
        });
    }

    public async Task<GiftCertificate> IssueCertificateAsync(decimal amount, DateTime? expiresAt, Guid? userId)
    {
        if (amount <= 0) throw new InvalidOperationException("Сума сертифіката > 0.");
        var code = $"GC{DateTime.UtcNow:yyMMdd}{Random.Shared.Next(1000, 9999)}";
        var cert = new GiftCertificate
        {
            Code = code,
            InitialAmount = amount,
            Balance = amount,
            Status = GiftCertStatus.Active,
            ExpiresAt = expiresAt
        };
        db.GiftCertificates.Add(cert);
        await db.SaveChangesAsync();
        return cert;
    }

    public async Task<decimal> RedeemCertificateAsync(string code, decimal amount, Guid documentId)
    {
        var cert = await db.GiftCertificates.AsNoTracking().FirstOrDefaultAsync(c => c.Code == code)
            ?? throw new InvalidOperationException("Сертифікат не знайдено.");
        if (cert.Status != GiftCertStatus.Active)
            throw new InvalidOperationException("Сертифікат неактивний.");
        if (cert.ExpiresAt.HasValue && cert.ExpiresAt < DateTime.UtcNow)
        {
            await db.GiftCertificates
                .Where(c => c.Id == cert.Id && c.Status == GiftCertStatus.Active)
                .ExecuteUpdateAsync(s => s.SetProperty(c => c.Status, GiftCertStatus.Expired));
            throw new InvalidOperationException("Сертифікат прострочено.");
        }

        var updated = await db.GiftCertificates
            .Where(c => c.Id == cert.Id && c.Status == GiftCertStatus.Active && c.Balance >= amount)
            .ExecuteUpdateAsync(s => s
                .SetProperty(c => c.Balance, c => c.Balance - amount)
                .SetProperty(c => c.Status, c => c.Balance - amount <= 0 ? GiftCertStatus.Redeemed : GiftCertStatus.Active));
        if (updated == 0)
            throw new InvalidOperationException($"На сертифікаті недостатньо коштів (доступно {cert.Balance}).");

        var tracked = db.ChangeTracker.Entries<GiftCertificate>().FirstOrDefault(e => e.Entity.Id == cert.Id);
        if (tracked is not null) await tracked.ReloadAsync();

        return amount;
    }

    public async Task<List<PromoRule>> ListPromosAsync() =>
        await db.PromoRules.OrderByDescending(p => p.IsActive).ThenBy(p => p.Name).ToListAsync();

    public async Task<PromoRule> UpsertPromoAsync(PromoRule rule)
    {
        if (rule.Id == Guid.Empty || !await db.PromoRules.AnyAsync(p => p.Id == rule.Id))
        {
            rule.Id = rule.Id == Guid.Empty ? Guid.NewGuid() : rule.Id;
            db.PromoRules.Add(rule);
        }
        else
        {
            db.PromoRules.Update(rule);
        }
        await db.SaveChangesAsync();
        return rule;
    }
}
