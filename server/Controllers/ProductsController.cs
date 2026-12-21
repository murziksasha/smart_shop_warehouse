using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SoftForTorg.Server.Auth;
using SoftForTorg.Server.Data;
using SoftForTorg.Server.Domain;
using SoftForTorg.Server.Hubs;
using SoftForTorg.Server.Services;
using SoftForTorg.Shared;

namespace SoftForTorg.Server.Controllers;

public record ProductDto(
    Guid Id,
    string Name,
    string? Article,
    string? Barcode,
    string Unit,
    decimal PurchasePrice,
    decimal RetailPrice,
    decimal? WholesalePrice,
    Guid? ProductTypeId,
    string? ProductTypeName,
    bool IsService,
    bool IsActive
);

public record ProductInput(
    string Name,
    string? Article,
    string? Barcode,
    string Unit,
    decimal PurchasePrice,
    decimal RetailPrice,
    decimal? WholesalePrice,
    Guid? ProductTypeId,
    bool IsService = false
);

/// <summary>Partial update for inline grid editing (only sent fields change).</summary>
public record ProductPatch(
    string? Name = null,
    string? Article = null,
    string? Barcode = null,
    string? Unit = null,
    decimal? PurchasePrice = null,
    decimal? RetailPrice = null,
    decimal? WholesalePrice = null,
    Guid? ProductTypeId = null,
    bool ClearProductType = false,
    bool? IsService = null
);

[ApiController]
[Authorize]
[Route("api/products")]
public class ProductsController(AppDbContext db, PriceHistoryService priceHistory, IRealtimeNotifier realtime) : ControllerBase
{
    [HttpGet]
    [RequirePermission(Permissions.ProductsView, Permissions.PosUse)]
    public async Task<ActionResult<List<ProductDto>>> List([FromQuery] string? q, [FromQuery] int take = 200)
    {
        take = Math.Clamp(take, 1, 500);
        var query = BuildProductQuery(q);
        var items = await query.OrderBy(p => p.Name).Take(take).ToListAsync();
        return Ok(items.Select(Map).ToList());
    }

    /// <summary>Wave 22: server-side pagination for large catalogs (10k+ SKU).</summary>
    [HttpGet("page")]
    [RequirePermission(Permissions.ProductsView, Permissions.PosUse)]
    public async Task<ActionResult> Page(
        [FromQuery] string? q,
        [FromQuery] int skip = 0,
        [FromQuery] int take = 50,
        [FromQuery] string? sort = "name",
        [FromQuery] string? dir = "asc",
        [FromQuery] Guid? typeId = null)
    {
        skip = Math.Max(0, skip);
        take = Math.Clamp(take, 1, 100);
        var query = BuildProductQuery(q);
        if (typeId.HasValue)
            query = query.Where(p => p.ProductTypeId == typeId);

        var total = await query.CountAsync();
        var ordered = (sort?.ToLowerInvariant()) switch
        {
            "retail" or "retailprice" => dir == "desc"
                ? query.OrderByDescending(p => p.RetailPrice)
                : query.OrderBy(p => p.RetailPrice),
            "purchase" or "purchaseprice" => dir == "desc"
                ? query.OrderByDescending(p => p.PurchasePrice)
                : query.OrderBy(p => p.PurchasePrice),
            "article" => dir == "desc"
                ? query.OrderByDescending(p => p.Article)
                : query.OrderBy(p => p.Article),
            "barcode" => dir == "desc"
                ? query.OrderByDescending(p => p.Barcode)
                : query.OrderBy(p => p.Barcode),
            _ => dir == "desc"
                ? query.OrderByDescending(p => p.Name)
                : query.OrderBy(p => p.Name),
        };
        var items = await ordered.Skip(skip).Take(take).ToListAsync();
        return Ok(new
        {
            items = items.Select(Map).ToList(),
            total,
            skip,
            take
        });
    }

    /// <summary>Wave 33: full catalog for client XLSX (capped).</summary>
    [HttpGet("export-all")]
    [RequirePermission(Permissions.ProductsView, Permissions.ProductsEdit)]
    public async Task<ActionResult> ExportAll([FromQuery] string? q, [FromQuery] int max = 50_000)
    {
        max = Math.Clamp(max, 1, 50_000);
        var query = BuildProductQuery(q);
        var total = await query.CountAsync();
        var items = await query.OrderBy(p => p.Name).Take(max).ToListAsync();
        return Ok(new
        {
            items = items.Select(Map).ToList(),
            total,
            truncated = total > max
        });
    }

    private IQueryable<Product> BuildProductQuery(string? q)
    {
        var query = db.Products.Include(p => p.ProductType).Where(p => p.IsActive);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            query = query.Where(p =>
                p.Name.Contains(term) ||
                (p.Article != null && p.Article.Contains(term)) ||
                (p.Barcode != null && p.Barcode.Contains(term)));
        }
        return query;
    }

    [HttpGet("by-barcode/{barcode}")]
    [RequirePermission(Permissions.ProductsView, Permissions.PosUse)]
    public async Task<ActionResult<ProductDto>> ByBarcode(string barcode)
    {
        var product = await db.Products.Include(p => p.ProductType)
            .FirstOrDefaultAsync(p => p.Barcode == barcode && p.IsActive);
        return product is null ? NotFound(new { message = "Товар не знайдено" }) : Ok(Map(product));
    }

    [HttpGet("{id:guid}")]
    [RequirePermission(Permissions.ProductsView, Permissions.PosUse)]
    public async Task<ActionResult<ProductDto>> Get(Guid id)
    {
        var product = await db.Products.Include(p => p.ProductType).FirstOrDefaultAsync(p => p.Id == id);
        return product is null ? NotFound() : Ok(Map(product));
    }

    [HttpPost]
    [RequirePermission(Permissions.ProductsEdit)]
    public async Task<ActionResult<ProductDto>> Create([FromBody] ProductInput input)
    {
        if (string.IsNullOrWhiteSpace(input.Name))
            return BadRequest(new { message = "Назва обов'язкова" });

        var product = new Product
        {
            Name = input.Name.Trim(),
            Article = input.Article?.Trim(),
            Barcode = string.IsNullOrWhiteSpace(input.Barcode) ? BarcodeUtil.GenerateEan13("200") : input.Barcode.Trim(),
            Unit = string.IsNullOrWhiteSpace(input.Unit) ? "шт" : input.Unit.Trim(),
            PurchasePrice = input.PurchasePrice,
            RetailPrice = input.RetailPrice,
            WholesalePrice = input.WholesalePrice,
            ProductTypeId = input.ProductTypeId,
            IsService = input.IsService
        };
        db.Products.Add(product);
        await db.SaveChangesAsync();
        await db.Entry(product).Reference(p => p.ProductType).LoadAsync();
        await realtime.NotifyProductChangedAsync(product.Id, "created");
        return CreatedAtAction(nameof(Get), new { id = product.Id }, Map(product));
    }

    [HttpPut("{id:guid}")]
    [RequirePermission(Permissions.ProductsEdit)]
    public async Task<ActionResult<ProductDto>> Update(Guid id, [FromBody] ProductInput input)
    {
        var product = await db.Products.Include(p => p.ProductType).FirstOrDefaultAsync(p => p.Id == id);
        if (product is null) return NotFound();

        var oldP = product.PurchasePrice;
        var oldR = product.RetailPrice;
        var oldW = product.WholesalePrice;

        if (string.IsNullOrWhiteSpace(input.Name))
            return BadRequest(new { message = "Назва обов'язкова" });

        product.Name = input.Name.Trim();
        product.Article = input.Article?.Trim();
        product.Barcode = input.Barcode?.Trim();
        product.Unit = string.IsNullOrWhiteSpace(input.Unit) ? product.Unit : input.Unit.Trim();
        product.PurchasePrice = input.PurchasePrice;
        product.RetailPrice = input.RetailPrice;
        product.WholesalePrice = input.WholesalePrice;
        product.ProductTypeId = input.ProductTypeId;
        product.IsService = input.IsService;
        product.UpdatedAt = DateTime.UtcNow;
        priceHistory.Track(product, oldP, oldR, oldW, "manual", null);
        await db.SaveChangesAsync();
        await db.Entry(product).Reference(p => p.ProductType).LoadAsync();
        await realtime.NotifyProductChangedAsync(product.Id, "updated");
        return Ok(Map(product));
    }

    [HttpPatch("{id:guid}")]
    [RequirePermission(Permissions.ProductsEdit)]
    public async Task<ActionResult<ProductDto>> Patch(Guid id, [FromBody] ProductPatch input)
    {
        var product = await db.Products.Include(p => p.ProductType).FirstOrDefaultAsync(p => p.Id == id);
        if (product is null) return NotFound();
        if (!product.IsActive)
            return BadRequest(new { message = "Неможливо редагувати архівний товар" });

        var oldP = product.PurchasePrice;
        var oldR = product.RetailPrice;
        var oldW = product.WholesalePrice;
        var priceChanged = false;

        if (input.Name is not null)
        {
            if (string.IsNullOrWhiteSpace(input.Name))
                return BadRequest(new { message = "Назва не може бути порожньою" });
            product.Name = input.Name.Trim();
        }
        if (input.Article is not null)
            product.Article = string.IsNullOrWhiteSpace(input.Article) ? null : input.Article.Trim();
        if (input.Barcode is not null)
            product.Barcode = string.IsNullOrWhiteSpace(input.Barcode) ? null : input.Barcode.Trim();
        if (input.Unit is not null)
            product.Unit = string.IsNullOrWhiteSpace(input.Unit) ? product.Unit : input.Unit.Trim();
        if (input.PurchasePrice is { } pp)
        {
            if (pp < 0) return BadRequest(new { message = "Закупівельна ціна ≥ 0" });
            product.PurchasePrice = pp;
            priceChanged = true;
        }
        if (input.RetailPrice is { } rp)
        {
            if (rp < 0) return BadRequest(new { message = "Роздрібна ціна ≥ 0" });
            product.RetailPrice = rp;
            priceChanged = true;
        }
        if (input.WholesalePrice is { } wp)
        {
            product.WholesalePrice = wp;
            priceChanged = true;
        }
        if (input.ClearProductType)
            product.ProductTypeId = null;
        else if (input.ProductTypeId.HasValue)
            product.ProductTypeId = input.ProductTypeId;
        if (input.IsService is { } svc)
            product.IsService = svc;

        product.UpdatedAt = DateTime.UtcNow;
        if (priceChanged)
            priceHistory.Track(product, oldP, oldR, oldW, "inline", null);

        await db.SaveChangesAsync();
        await db.Entry(product).Reference(p => p.ProductType).LoadAsync();
        await realtime.NotifyProductChangedAsync(product.Id, "patched");
        return Ok(Map(product));
    }

    [HttpGet("types")]
    [RequirePermission(Permissions.ProductsView, Permissions.PosUse)]
    public async Task<ActionResult<List<object>>> Types()
    {
        var types = await db.ProductTypes.Where(t => t.IsActive).OrderBy(t => t.Name)
            .Select(t => new { t.Id, t.Name }).ToListAsync();
        return Ok(types);
    }

    public record ProductTypeInput(string Name);

    [HttpPost("types")]
    [RequirePermission(Permissions.ProductsEdit)]
    public async Task<ActionResult> CreateType([FromBody] ProductTypeInput input)
    {
        if (string.IsNullOrWhiteSpace(input.Name))
            return BadRequest(new { message = "Назва виду обов'язкова" });
        var t = new ProductType { Name = input.Name.Trim() };
        db.ProductTypes.Add(t);
        await db.SaveChangesAsync();
        return Ok(new { t.Id, t.Name });
    }

    [HttpPut("types/{id:guid}")]
    [RequirePermission(Permissions.ProductsEdit)]
    public async Task<ActionResult> UpdateType(Guid id, [FromBody] ProductTypeInput input)
    {
        var t = await db.ProductTypes.FindAsync(id);
        if (t is null) return NotFound();
        t.Name = input.Name.Trim();
        await db.SaveChangesAsync();
        return Ok(new { t.Id, t.Name });
    }

    [HttpDelete("types/{id:guid}")]
    [RequirePermission(Permissions.ProductsEdit)]
    public async Task<ActionResult> DeleteType(Guid id)
    {
        var t = await db.ProductTypes.FindAsync(id);
        if (t is null) return NotFound();
        t.IsActive = false;
        await db.SaveChangesAsync();
        return NoContent();
    }

    [HttpGet("{id:guid}/price")]
    [RequirePermission(Permissions.ProductsView, Permissions.PosUse, Permissions.DocumentsPost)]
    public async Task<ActionResult> ResolvePrice(
        Guid id,
        [FromQuery] decimal qty = 1,
        [FromQuery] bool wholesale = false,
        [FromQuery] Guid? partnerId = null,
        [FromServices] SoftForTorg.Server.Services.PricingService pricing = null!)
    {
        try
        {
            var price = await pricing.ResolvePriceAsync(id, qty, wholesale, partnerId);
            return Ok(new { productId = id, qty, wholesale, price });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpGet("{id:guid}/bom")]
    [RequirePermission(Permissions.ProductsView, Permissions.PosUse, Permissions.DocumentsPost)]
    public async Task<ActionResult> GetBom(Guid id)
    {
        var items = await db.BomComponents
            .Include(b => b.ComponentProduct)
            .Where(b => b.ProductId == id)
            .Select(b => new
            {
                b.Id,
                b.ComponentProductId,
                name = b.ComponentProduct!.Name,
                b.Quantity
            })
            .ToListAsync();
        return Ok(items);
    }

    public record BomInput(List<BomLineInput> Components);
    public record BomLineInput(Guid ComponentProductId, decimal Quantity);

    [HttpPut("{id:guid}/bom")]
    [RequirePermission(Permissions.ProductsEdit)]
    public async Task<ActionResult> SetBom(Guid id, [FromBody] BomInput input)
    {
        if (await db.Products.FindAsync(id) is null) return NotFound();
        var old = db.BomComponents.Where(b => b.ProductId == id);
        db.BomComponents.RemoveRange(old);
        foreach (var c in input.Components ?? [])
        {
            db.BomComponents.Add(new BomComponent
            {
                ProductId = id,
                ComponentProductId = c.ComponentProductId,
                Quantity = c.Quantity
            });
        }
        await db.SaveChangesAsync();
        return await GetBom(id);
    }

    private static ProductDto Map(Product p) => new(
        p.Id, p.Name, p.Article, p.Barcode, p.Unit,
        p.PurchasePrice, p.RetailPrice, p.WholesalePrice,
        p.ProductTypeId, p.ProductType?.Name, p.IsService, p.IsActive
    );
}
