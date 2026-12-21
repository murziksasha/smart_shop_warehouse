using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SoftForTorg.Server.Auth;
using SoftForTorg.Server.Data;
using SoftForTorg.Server.Services;
using SoftForTorg.Shared;

namespace SoftForTorg.Server.Controllers;

/// <summary>Wave 53: period status, return reasons, supplier payables, WoW sales.</summary>
[ApiController]
[Authorize]
[Route("api")]
public class Wave53Controller(AppDbContext db, PeriodService periods) : ControllerBase
{
    /// <summary>Whether posting is allowed for "today" / open period info.</summary>
    [HttpGet("periods/status")]
    [RequirePermission(Permissions.DocumentsView, Permissions.PosUse, Permissions.ReportsView)]
    public async Task<ActionResult> PeriodStatus()
    {
        var lastClosed = await periods.GetLastClosedToAsync();
        var today = DateTime.UtcNow.Date;
        var lockedToday = lastClosed.HasValue && today <= lastClosed.Value.Date;
        var openDraftsInClosed = 0;
        if (lastClosed.HasValue)
        {
            openDraftsInClosed = await db.Documents.CountAsync(d =>
                d.Status == DocumentStatus.Draft &&
                d.DocumentDate.Date <= lastClosed.Value.Date);
        }

        return Ok(new
        {
            lastClosedTo = lastClosed,
            today,
            lockedToday,
            canPostToday = !lockedToday,
            openDraftsInClosedPeriod = openDraftsInClosed,
            message = lockedToday
                ? $"Період закрито до {lastClosed:dd.MM.yyyy} — нові проведення на закриті дати заблоковані."
                : lastClosed.HasValue
                    ? $"Період відкрито з {lastClosed.Value.Date.AddDays(1):dd.MM.yyyy}."
                    : "Періоди ще не закривались."
        });
    }

    /// <summary>Standard return reasons for POS chips.</summary>
    [HttpGet("pos/return-reasons")]
    [RequirePermission(Permissions.PosUse)]
    public ActionResult ReturnReasons() => Ok(new
    {
        items = new[]
        {
            "Брак / дефект",
            "Не підійшов розмір",
            "Не сподобалось",
            "Помилка касира",
            "Обмін",
            "Інше"
        }
    });

    /// <summary>Top suppliers we owe (receipts not fully paid).</summary>
    [HttpGet("reports/supplier-payables")]
    [RequirePermission(Permissions.FinanceView, Permissions.ReportsView, Permissions.PartnersView)]
    public async Task<ActionResult> SupplierPayables([FromQuery] int take = 15)
    {
        take = Math.Clamp(take, 1, 50);
        var docs = await db.Documents.AsNoTracking()
            .Where(d => d.Status == DocumentStatus.Posted
                        && d.Type == DocumentType.Receipt
                        && d.PartnerId != null)
            .Select(d => new
            {
                d.PartnerId,
                due = d.TotalAmount - d.PaidCash - d.PaidCard
            })
            .ToListAsync();

        var settledRows = await db.PartnerSettlements.AsNoTracking()
            .Where(s => s.Kind == "to_supplier")
            .Select(s => new { s.PartnerId, s.Amount })
            .ToListAsync();
        var settled = settledRows
            .GroupBy(s => s.PartnerId)
            .ToDictionary(g => g.Key, g => g.Sum(x => x.Amount));

        var byPartner = docs
            .GroupBy(d => d.PartnerId!.Value)
            .Select(g =>
            {
                settled.TryGetValue(g.Key, out var paidSettle);
                var rawDue = g.Sum(x => Math.Max(0, x.due));
                return new { PartnerId = g.Key, payable = Math.Max(0, rawDue - paidSettle) };
            })
            .Where(x => x.payable > 0.01m)
            .OrderByDescending(x => x.payable)
            .Take(take)
            .ToList();

        var ids = byPartner.Select(x => x.PartnerId).ToList();
        var names = await db.Partners.AsNoTracking()
            .Where(p => ids.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, p => new { p.Name, p.Phone });

        return Ok(new
        {
            totalPayable = byPartner.Sum(x => x.payable),
            items = byPartner.Select(x =>
            {
                names.TryGetValue(x.PartnerId, out var n);
                return new
                {
                    partnerId = x.PartnerId,
                    name = n?.Name ?? "?",
                    phone = n?.Phone,
                    payable = Math.Round(x.payable, 2)
                };
            })
        });
    }

    /// <summary>This calendar week vs previous week sales (UTC).</summary>
    [HttpGet("reports/sales-wow")]
    [RequirePermission(Permissions.ReportsView, Permissions.PosUse)]
    public async Task<ActionResult> SalesWow()
    {
        var today = DateTime.UtcNow.Date;
        // Monday-start week
        var delta = ((int)today.DayOfWeek + 6) % 7;
        var weekStart = today.AddDays(-delta);
        var prevStart = weekStart.AddDays(-7);

        async Task<(int checks, decimal revenue)> Range(DateTime from, DateTime to)
        {
            var sales = await db.Documents.AsNoTracking()
                .Where(d => d.Type == DocumentType.Sale && d.Status == DocumentStatus.Posted
                            && d.PostedAt >= from && d.PostedAt < to)
                .Select(d => d.TotalAmount)
                .ToListAsync();
            return (sales.Count, sales.Sum());
        }

        var cur = await Range(weekStart, weekStart.AddDays(7));
        var prev = await Range(prevStart, weekStart);
        var revDelta = prev.revenue == 0
            ? (cur.revenue > 0 ? 100m : 0m)
            : Math.Round((cur.revenue - prev.revenue) / prev.revenue * 100m, 1, MidpointRounding.AwayFromZero);

        return Ok(new
        {
            weekStart,
            prevWeekStart = prevStart,
            current = new { checks = cur.checks, revenue = cur.revenue },
            previous = new { checks = prev.checks, revenue = prev.revenue },
            revenueDeltaPercent = revDelta,
            checksDelta = cur.checks - prev.checks
        });
    }
}
