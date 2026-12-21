using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SoftForTorg.Server.Auth;
using SoftForTorg.Server.Data;
using SoftForTorg.Server.Domain;
using SoftForTorg.Shared;

namespace SoftForTorg.Server.Controllers;

public record ShiftNoteRequest(string? Note);

/// <summary>Wave 49: gift lookup, search+stock, shift note, top today.</summary>
[ApiController]
[Authorize]
[Route("api")]
public class Wave49Controller(AppDbContext db) : ControllerBase
{
    private Guid UserId()
    {
        var id = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        return Guid.Parse(id!);
    }

    /// <summary>POS-friendly gift certificate lookup (balance / usable).</summary>
    [HttpGet("pos/gift-cert/{code}")]
    [RequirePermission(Permissions.PosUse, Permissions.PartnersView)]
    public async Task<ActionResult> GiftLookup(string code)
    {
        code = Uri.UnescapeDataString(code ?? "").Trim();
        if (string.IsNullOrWhiteSpace(code))
            return BadRequest(new { message = "Порожній код" });

        var c = await db.GiftCertificates.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Code == code);
        if (c is null)
            return NotFound(new { message = "Сертифікат не знайдено", found = false });

        var expired = c.ExpiresAt.HasValue && c.ExpiresAt.Value < DateTime.UtcNow;
        var usable = !expired
                     && c.Status == GiftCertStatus.Active
                     && c.Balance > 0;

        return Ok(new
        {
            found = true,
            code = c.Code,
            balance = c.Balance,
            initialAmount = c.InitialAmount,
            status = c.Status.ToString(),
            expiresAt = c.ExpiresAt,
            expired,
            usable,
            message = usable
                ? $"Доступно {c.Balance:0.##} ₴"
                : expired
                    ? "Термін дії минув"
                    : c.Status != GiftCertStatus.Active
                        ? $"Статус: {c.Status}"
                        : "Нульовий баланс"
        });
    }

    /// <summary>
    /// Global search with stock on products (palette / POS).
    /// Adds available stock (default warehouse sum) for product hits.
    /// </summary>
    [HttpGet("search/rich")]
    [RequirePermission(Permissions.ProductsView, Permissions.PosUse, Permissions.DocumentsView)]
    public async Task<ActionResult> SearchRich([FromQuery] string q, [FromQuery] int take = 20)
    {
        if (string.IsNullOrWhiteSpace(q)) return Ok(Array.Empty<object>());
        var term = q.Trim();
        take = Math.Clamp(take, 1, 40);

        var products = await db.Products.AsNoTracking()
            .Where(p => p.IsActive &&
                (p.Name.Contains(term) ||
                 (p.Barcode != null && p.Barcode.Contains(term)) ||
                 (p.Article != null && p.Article.Contains(term)) ||
                 p.Barcode == term ||
                 p.Article == term))
            .OrderBy(p => p.Barcode == term ? 0 : p.Article == term ? 1 : 2)
            .ThenBy(p => p.Name)
            .Take(take)
            .Select(p => new { p.Id, p.Name, p.Barcode, p.Article, p.RetailPrice, p.Unit })
            .ToListAsync();

        var pids = products.Select(p => p.Id).ToList();
        var balRows = await db.StockBalances.AsNoTracking()
            .Where(b => pids.Contains(b.ProductId))
            .Select(b => new { b.ProductId, b.Quantity, b.ReservedQuantity })
            .ToListAsync();
        var balMap = balRows
            .GroupBy(b => b.ProductId)
            .ToDictionary(g => g.Key, g => g.Sum(x => x.Quantity - x.ReservedQuantity));

        var productHits = products.Select(p => (object)new
        {
            type = "product",
            id = p.Id,
            title = p.Name,
            subtitle = p.Barcode ?? p.Article,
            retailPrice = p.RetailPrice,
            unit = p.Unit,
            available = balMap.GetValueOrDefault(p.Id, 0m),
            score = p.Barcode == term || p.Article == term ? 0 : 2
        }).ToList();

        var partners = await db.Partners.AsNoTracking()
            .Where(p => p.IsActive &&
                (p.Name.Contains(term) ||
                 (p.Phone != null && p.Phone.Contains(term)) ||
                 (p.DiscountCardCode != null && p.DiscountCardCode == term)))
            .Take(take)
            .Select(p => new { type = "partner", id = p.Id, title = p.Name, subtitle = p.Phone, available = (decimal?)null, score = 2 })
            .ToListAsync();

        var docs = await db.Documents.AsNoTracking()
            .Where(d => d.Number.Contains(term) ||
                        (d.FiscalFiscalNumber != null && d.FiscalFiscalNumber.Contains(term)))
            .OrderByDescending(d => d.DocumentDate)
            .Take(take)
            .Select(d => new { type = "document", id = d.Id, title = d.Number, subtitle = d.Type.ToString(), available = (decimal?)null, score = 2 })
            .ToListAsync();

        var merged = productHits
            .Concat(partners.Select(p => (object)p))
            .Concat(docs.Select(d => (object)d))
            .Take(take * 2)
            .ToList();

        return Ok(merged);
    }

    /// <summary>Shift handover note (AppSettings, no schema change).</summary>
    [HttpGet("cash/shift/{id:guid}/note")]
    [RequirePermission(Permissions.PosUse)]
    public async Task<ActionResult> GetShiftNote(Guid id)
    {
        var shift = await db.CashShifts.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id);
        if (shift is null) return NotFound(new { message = "Зміну не знайдено" });
        if (!await User.CanAccessCenterAsync(db, UserId(), shift.AccountingCenterId, Permissions.ReportsView))
            return Forbid();
        var key = NoteKey(id);
        var row = await db.AppSettings.AsNoTracking().FirstOrDefaultAsync(s => s.Key == key);
        return Ok(new { shiftId = id, note = row?.Value ?? "" });
    }

    [HttpPut("cash/shift/{id:guid}/note")]
    [RequirePermission(Permissions.PosUse)]
    public async Task<ActionResult> PutShiftNote(Guid id, [FromBody] ShiftNoteRequest body)
    {
        var shift = await db.CashShifts.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id);
        if (shift is null) return NotFound(new { message = "Зміну не знайдено" });
        if (!await User.CanMutateShiftAsync(db, UserId(), shift, Permissions.ReportsView))
            return Forbid();

        var key = NoteKey(id);
        var note = (body.Note ?? "").Trim();
        if (note.Length > 500) note = note[..500];

        var row = await db.AppSettings.FirstOrDefaultAsync(s => s.Key == key);
        if (string.IsNullOrEmpty(note))
        {
            if (row is not null)
            {
                db.AppSettings.Remove(row);
                await db.SaveChangesAsync();
            }
            return Ok(new { shiftId = id, note = "" });
        }

        if (row is null)
            db.AppSettings.Add(new AppSetting { Key = key, Value = note });
        else
            row.Value = note;
        await db.SaveChangesAsync();
        return Ok(new { shiftId = id, note });
    }

    /// <summary>Top products sold today (dashboard strip).</summary>
    [HttpGet("reports/top-products-today")]
    [RequirePermission(Permissions.ReportsView, Permissions.PosUse)]
    public async Task<ActionResult> TopProductsToday([FromQuery] int take = 8)
    {
        take = Math.Clamp(take, 1, 30);
        var f = DateTime.UtcNow.Date;
        var t = f.AddDays(1);

        var saleLines = await db.Documents.AsNoTracking()
            .Where(d => d.Type == DocumentType.Sale && d.Status == DocumentStatus.Posted
                        && d.PostedAt >= f && d.PostedAt < t)
            .SelectMany(d => d.Lines)
            .Select(l => new { l.ProductId, l.Quantity, l.Amount })
            .ToListAsync();
        var sales = saleLines
            .GroupBy(l => l.ProductId)
            .Select(g => new
            {
                ProductId = g.Key,
                Qty = g.Sum(x => x.Quantity),
                Amount = g.Sum(x => x.Amount)
            })
            .OrderByDescending(x => x.Amount)
            .Take(take)
            .ToList();

        var ids = sales.Select(s => s.ProductId).ToList();
        var names = await db.Products.AsNoTracking()
            .Where(p => ids.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, p => new { p.Name, p.Barcode });

        return Ok(new
        {
            day = f,
            items = sales.Select(s =>
            {
                names.TryGetValue(s.ProductId, out var n);
                return new
                {
                    productId = s.ProductId,
                    name = n?.Name ?? "?",
                    barcode = n?.Barcode,
                    qty = s.Qty,
                    amount = s.Amount
                };
            })
        });
    }

    static string NoteKey(Guid shiftId) => "cash.shift.note." + shiftId.ToString("N");
}
