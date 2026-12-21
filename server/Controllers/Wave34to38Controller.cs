using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SoftForTorg.Server.Auth;
using SoftForTorg.Server.Data;
using SoftForTorg.Server.Domain;
using SoftForTorg.Server.Services;
using SoftForTorg.Shared;

namespace SoftForTorg.Server.Controllers;

public record BulkPostRequest(List<Guid> Ids);
public record FromLowStockRequest(Guid WarehouseId, Guid? PartnerId, string? Comment);
public record TransferRequestBody(Guid FromWarehouseId, Guid ToWarehouseId, string? Comment, List<DocumentLineInput> Lines);
public record QuickItemsBody(List<Guid> ProductIds);
public record RoleTemplateApply(string TemplateCode, string Login, string DisplayName, string Password);

/// <summary>Waves 34–38: store ops, POS 3.0, multi-store, security admin APIs.</summary>
[ApiController]
[Authorize]
[Route("api")]
public class Wave34to38Controller(
    AppDbContext db,
    XlsxImportService xlsx,
    DocumentService documents,
    AuditService audit) : ControllerBase
{
    private Guid UserId()
    {
        var id = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        return Guid.Parse(id!);
    }

    // ═══════════════ Wave 34: XLSX import ═══════════════

    [HttpPost("import-export/products.xlsx")]
    [RequirePermission(Permissions.ProductsEdit)]
    [RequestSizeLimit(20_000_000)]
    public async Task<ActionResult> ImportProductsXlsx(
        [FromQuery] bool dryRun = true,
        [FromQuery] string matchBy = "barcode")
    {
        if (!Request.HasFormContentType || Request.Form.Files.Count == 0)
            return BadRequest(new { message = "Очікується multipart файл .xlsx або .csv" });

        var file = Request.Form.Files[0];
        if (file.Length > 15_000_000)
            return BadRequest(new { message = "Файл завеликий (макс 15 МБ)" });

        List<ProductImportRowDto> rows;
        await using var stream = file.OpenReadStream();
        var name = file.FileName.ToLowerInvariant();
        try
        {
            if (name.EndsWith(".csv") || name.EndsWith(".txt"))
            {
                using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
                var csv = await reader.ReadToEndAsync();
                rows = XlsxImportService.ParseCsv(csv);
            }
            else
            {
                rows = XlsxImportService.ParseXlsx(stream);
            }
        }
        catch (Exception ex)
        {
            return BadRequest(new { message = "Не вдалося прочитати файл: " + ex.Message });
        }

        if (rows.Count == 0)
            return BadRequest(new { message = "Немає рядків даних (перевірте заголовки)" });

        var result = await xlsx.ImportProductsAsync(rows, UserId(), dryRun, matchBy);
        return Ok(result);
    }

    /// <summary>JSON rows import (tests + advanced clients).</summary>
    [HttpPost("import-export/products-rows")]
    [RequirePermission(Permissions.ProductsEdit)]
    public async Task<ActionResult> ImportProductRows(
        [FromBody] List<ProductImportRowDto> rows,
        [FromQuery] bool dryRun = true,
        [FromQuery] string matchBy = "barcode")
    {
        if (rows is null || rows.Count == 0)
            return BadRequest(new { message = "Порожній список" });
        var result = await xlsx.ImportProductsAsync(rows, UserId(), dryRun, matchBy);
        return Ok(result);
    }

    // ═══════════════ Wave 34: LOW → supplier order draft ═══════════════

    [HttpPost("supplier-orders/from-low-stock")]
    [RequirePermission(Permissions.DocumentsPost)]
    public async Task<ActionResult> SupplierFromLow([FromBody] FromLowStockRequest body)
    {
        try
        {
            var limitRows = await db.StockLimits.AsNoTracking()
                .Where(l => l.WarehouseId == body.WarehouseId)
                .ToListAsync();
            var lines = new List<DocumentLineInput>();
            foreach (var l in limitRows)
            {
                var bal = await db.StockBalances.AsNoTracking()
                    .FirstOrDefaultAsync(b => b.WarehouseId == l.WarehouseId && b.ProductId == l.ProductId);
                var qty = bal?.Quantity ?? 0;
                if (qty > l.MinQty) continue;
                var orderQty = Math.Max(l.MaxQty - qty, l.MinQty > 0 ? l.MinQty : 1);
                if (orderQty <= 0) orderQty = 1;
                var p = await db.Products.AsNoTracking().FirstOrDefaultAsync(x => x.Id == l.ProductId);
                var purchase = p?.PurchasePrice ?? 0;
                lines.Add(new DocumentLineInput(l.ProductId, orderQty, purchase, purchase, 0));
            }

            if (lines.Count == 0)
                return BadRequest(new { message = "Немає позицій нижче мінімуму" });

            var created = await documents.CreateAsync(new CreateDocumentRequest(
                DocumentType.Receipt,
                body.WarehouseId,
                body.PartnerId,
                null, null, null,
                $"[Замовлення постачальнику] {body.Comment ?? "з LOW"}".Trim(),
                lines,
                PostImmediately: false
            ), UserId());

            await audit.LogAsync(UserId(), "supplier_from_low", "Document", created.Id.ToString(), created.Number);
            return Ok(new
            {
                created.Id,
                created.Number,
                created.Status,
                lines = lines.Count,
                message = "Чернетка замовлення постачальнику створена"
            });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    // ═══════════════ Wave 34: bulk post drafts ═══════════════

    [HttpPost("documents/bulk-post")]
    [RequirePermission(Permissions.DocumentsPost)]
    public async Task<ActionResult> BulkPost([FromBody] BulkPostRequest body)
    {
        if (body.Ids is null || body.Ids.Count == 0)
            return BadRequest(new { message = "Порожній список" });
        var ids = body.Ids.Take(50).ToList();
        var ok = new List<object>();
        var fail = new List<object>();
        foreach (var id in ids)
        {
            try
            {
                var doc = await documents.PostAsync(id, UserId());
                ok.Add(new { id, number = doc.Number });
            }
            catch (Exception ex)
            {
                fail.Add(new { id, message = ex.Message });
            }
        }
        await audit.LogAsync(UserId(), "bulk_post", "Document", null, $"ok={ok.Count};fail={fail.Count}");
        return Ok(new { posted = ok.Count, failed = fail.Count, ok, fail });
    }

    // ═══════════════ Wave 35: sale lookup + quick items ═══════════════

    [HttpGet("pos/sale-lookup")]
    [RequirePermission(Permissions.PosUse, Permissions.DocumentsView)]
    public async Task<ActionResult> SaleLookup([FromQuery] string? number, [FromQuery] int take = 20)
    {
        take = Math.Clamp(take, 1, 50);
        var q = db.Documents.AsNoTracking()
            .Include(d => d.Lines).ThenInclude(l => l.Product)
            .Include(d => d.Partner)
            .Where(d => d.Type == DocumentType.Sale && d.Status == DocumentStatus.Posted);

        if (!string.IsNullOrWhiteSpace(number))
        {
            var term = number.Trim();
            q = q.Where(d =>
                d.Number.Contains(term) ||
                (d.FiscalFiscalNumber != null && d.FiscalFiscalNumber.Contains(term)));
        }

        var items = await q.OrderByDescending(d => d.PostedAt ?? d.DocumentDate)
            .Take(take)
            .ToListAsync();

        return Ok(items.Select(d => new
        {
            d.Id,
            d.Number,
            d.DocumentDate,
            d.PostedAt,
            d.TotalAmount,
            d.PartnerId,
            partnerName = d.Partner?.Name,
            d.FiscalFiscalNumber,
            d.WarehouseId,
            lines = d.Lines.OrderBy(l => l.LineNo).Select(l => new
            {
                l.ProductId,
                productName = l.Product?.Name,
                barcode = l.Product?.Barcode,
                l.Quantity,
                l.Price,
                l.DiscountPercent,
                l.PurchasePrice
            })
        }));
    }

    [HttpGet("pos/quick-items")]
    [RequirePermission(Permissions.PosUse)]
    public async Task<ActionResult> GetQuickItems([FromQuery] string? stationCode)
    {
        var key = QuickKey(stationCode);
        var row = await db.AppSettings.AsNoTracking().FirstOrDefaultAsync(s => s.Key == key);
        var ids = ParseGuidList(row?.Value);
        var products = ids.Count == 0
            ? []
            : await db.Products.AsNoTracking()
                .Where(p => ids.Contains(p.Id) && p.IsActive)
                .Select(p => new
                {
                    p.Id,
                    p.Name,
                    p.Barcode,
                    p.Article,
                    p.Unit,
                    p.RetailPrice,
                    p.PurchasePrice
                })
                .ToListAsync();
        // preserve order
        var map = products.ToDictionary(p => p.Id);
        var ordered = ids.Where(map.ContainsKey).Select(id => map[id]).ToList();
        return Ok(new { stationCode = stationCode ?? "default", productIds = ids, products = ordered });
    }

    [HttpPut("pos/quick-items")]
    [RequirePermission(Permissions.PosUse, Permissions.SettingsManage)]
    public async Task<ActionResult> PutQuickItems([FromQuery] string? stationCode, [FromBody] QuickItemsBody body)
    {
        var key = QuickKey(stationCode);
        var ids = (body.ProductIds ?? []).Take(24).Distinct().ToList();
        var json = JsonSerializer.Serialize(ids);
        var row = await db.AppSettings.FirstOrDefaultAsync(s => s.Key == key);
        if (row is null) db.AppSettings.Add(new AppSetting { Key = key, Value = json });
        else row.Value = json;
        await db.SaveChangesAsync();
        await audit.LogAsync(UserId(), "pos_quick_items", "AppSetting", key, $"n={ids.Count}");
        return await GetQuickItems(stationCode);
    }

    static string QuickKey(string? stationCode) =>
        "pos.quick." + (string.IsNullOrWhiteSpace(stationCode) ? "default" : stationCode.Trim().ToLowerInvariant());

    static List<Guid> ParseGuidList(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try
        {
            return JsonSerializer.Deserialize<List<Guid>>(json) ?? [];
        }
        catch { return []; }
    }

    // ═══════════════ Wave 36: stock compare + transfer request ═══════════════

    [HttpGet("warehouse/stock/compare")]
    [RequirePermission(Permissions.WarehouseView, Permissions.ReportsView)]
    public async Task<ActionResult> StockCompare(
        [FromQuery] string? q,
        [FromQuery] bool lowOnly = false,
        [FromQuery] int skip = 0,
        [FromQuery] int take = 50)
    {
        skip = Math.Max(0, skip);
        take = Math.Clamp(take, 1, 100);

        var warehouses = await db.Warehouses.AsNoTracking().OrderBy(w => w.Name).Take(12).ToListAsync();
        var productsQ = db.Products.AsNoTracking().Where(p => p.IsActive);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            productsQ = productsQ.Where(p =>
                p.Name.Contains(term) ||
                (p.Article != null && p.Article.Contains(term)) ||
                (p.Barcode != null && p.Barcode.Contains(term)));
        }

        var productIds = await productsQ.OrderBy(p => p.Name).Select(p => p.Id).ToListAsync();
        // load balances for these products
        var balances = await db.StockBalances.AsNoTracking()
            .Where(b => productIds.Contains(b.ProductId))
            .ToListAsync();
        var limitsRows = await db.StockLimits.AsNoTracking()
            .Where(l => productIds.Contains(l.ProductId))
            .ToListAsync();

        var products = await db.Products.AsNoTracking()
            .Where(p => productIds.Contains(p.Id))
            .OrderBy(p => p.Name)
            .Select(p => new { p.Id, p.Name, p.Article, p.Barcode, p.Unit, p.RetailPrice })
            .ToListAsync();

        var matrix = new List<object>();
        foreach (var p in products)
        {
            var cells = new List<object>();
            var anyLow = false;
            foreach (var w in warehouses)
            {
                var bal = balances.FirstOrDefault(b => b.ProductId == p.Id && b.WarehouseId == w.Id);
                var qty = bal?.Quantity ?? 0;
                var lim = limitsRows.FirstOrDefault(l => l.ProductId == p.Id && l.WarehouseId == w.Id);
                var min = lim?.MinQty;
                var low = min.HasValue && qty <= min.Value;
                if (low) anyLow = true;
                cells.Add(new
                {
                    warehouseId = w.Id,
                    warehouseName = w.Name,
                    qty,
                    minQty = min,
                    isLow = low
                });
            }
            if (lowOnly && !anyLow) continue;
            matrix.Add(new
            {
                productId = p.Id,
                p.Name,
                p.Article,
                p.Barcode,
                p.Unit,
                p.RetailPrice,
                anyLow,
                cells
            });
        }

        var total = matrix.Count;
        var items = matrix.Skip(skip).Take(take).ToList();
        return Ok(new
        {
            warehouses = warehouses.Select(w => new { w.Id, w.Name }),
            items,
            total,
            skip,
            take
        });
    }

    [HttpPost("warehouse/transfer-request")]
    [RequirePermission(Permissions.DocumentsPost)]
    public async Task<ActionResult> TransferRequest([FromBody] TransferRequestBody body)
    {
        if (body.FromWarehouseId == body.ToWarehouseId)
            return BadRequest(new { message = "Склади мають відрізнятися" });
        if (body.Lines is null || body.Lines.Count == 0)
            return BadRequest(new { message = "Додайте рядки" });

        try
        {
            var doc = await documents.CreateAsync(new CreateDocumentRequest(
                DocumentType.Transfer,
                body.FromWarehouseId,
                null, null, null,
                body.ToWarehouseId,
                body.Comment ?? "Заявка з порівняння складів",
                body.Lines,
                PostImmediately: false
            ), UserId());
            await audit.LogAsync(UserId(), "transfer_request", "Document", doc.Id.ToString(), doc.Number);
            return Ok(new { doc.Id, doc.Number, doc.Status, message = "Чернетка переміщення створена" });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    // ═══════════════ Wave 37: sessions + role templates ═══════════════

    [HttpPost("users/{id:guid}/revoke-sessions")]
    [RequirePermission(Permissions.UsersManage)]
    public async Task<ActionResult> RevokeSessions(Guid id)
    {
        var user = await db.Users.FindAsync(id);
        if (user is null) return NotFound();
        user.TokenVersion++;
        await db.SaveChangesAsync();
        await audit.LogAsync(UserId(), "revoke_sessions", "User", id.ToString(), user.Login);
        return Ok(new { user.Id, user.Login, user.TokenVersion, message = "Сесії завершено" });
    }

    [HttpGet("users/role-templates")]
    [RequirePermission(Permissions.UsersManage)]
    public ActionResult RoleTemplates()
    {
        return Ok(RoleTemplateCatalog.All);
    }

    [HttpPost("users/from-template")]
    [RequirePermission(Permissions.UsersManage)]
    public async Task<ActionResult> CreateFromTemplate(
        [FromBody] RoleTemplateApply body,
        [FromServices] IConfiguration config)
    {
        var tpl = RoleTemplateCatalog.All.FirstOrDefault(t =>
            t.Code.Equals(body.TemplateCode, StringComparison.OrdinalIgnoreCase));
        if (tpl is null) return BadRequest(new { message = "Невідомий шаблон" });

        var role = await db.Roles.FirstOrDefaultAsync(r => r.Code == tpl.RoleCode);
        if (role is null) return BadRequest(new { message = $"Роль {tpl.RoleCode} відсутня" });

        if ((string.Equals(role.Code, Roles.Owner, StringComparison.OrdinalIgnoreCase)
             || string.Equals(role.Code, Roles.Admin, StringComparison.OrdinalIgnoreCase))
            && !User.IsOwnerOrAdmin())
            return Forbid();

        var enforce = config.GetValue("Security:EnforcePasswordPolicy", true);
        var pwdErr = PasswordPolicy.Validate(body.Password, allowWeakDev: !enforce);
        if (pwdErr is not null) return BadRequest(new { message = pwdErr });
        if (await db.Users.AnyAsync(u => u.Login == body.Login.Trim()))
            return BadRequest(new { message = "Такий логін уже існує" });

        var user = new User
        {
            Login = body.Login.Trim(),
            DisplayName = body.DisplayName.Trim(),
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(body.Password),
            RoleId = role.Id
        };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        await audit.LogAsync(UserId(), "user_from_template", "User", user.Id.ToString(), $"{tpl.Code}:{user.Login}");
        return Ok(new
        {
            user.Id,
            user.Login,
            user.DisplayName,
            roleCode = role.Code,
            roleName = role.Name,
            template = tpl.Code
        });
    }

    [HttpGet("security/password-policy")]
    [RequirePermission(Permissions.UsersManage, Permissions.SettingsManage)]
    public ActionResult PasswordPolicyInfo([FromServices] IConfiguration config)
    {
        return Ok(new
        {
            enforce = config.GetValue("Security:EnforcePasswordPolicy", true),
            minLength = PasswordPolicy.MinLength,
            requireDigit = true,
            requireLetter = true,
            description = PasswordPolicy.Describe()
        });
    }
}

public record RoleTemplateInfo(string Code, string Name, string RoleCode, string Description);

public static class RoleTemplateCatalog
{
    public static readonly RoleTemplateInfo[] All =
    [
        new("cashier", "Касир", Roles.Cashier, "Каса, перегляд товарів/складу"),
        new("senior-cashier", "Старший касир", Roles.Cashier, "Каса + документи (якщо роль розширена)"),
        new("warehouse", "Склад", Roles.Merchandiser, "Товари, склад, приходи, переміщення"),
        new("owner", "Власник", Roles.Owner, "Повний доступ"),
        new("viewer", "Спостерігач", Roles.Viewer, "Лише перегляд звітів")
    ];
}
