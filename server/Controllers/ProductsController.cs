using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SoftForTorg.Server.Auth;
using SoftForTorg.Server.Data;
using SoftForTorg.Server.Domain;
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

[ApiController]
[Authorize]
[Route("api/products")]
public class ProductsController(AppDbContext db, PriceHistoryService priceHistory) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<List<ProductDto>>> List([FromQuery] string? q, [FromQuery] int take = 200)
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

        var items = await query.OrderBy(p => p.Name).Take(take).ToListAsync();
        return Ok(items.Select(Map).ToList());
    }

    [HttpGet("by-barcode/{barcode}")]
    public async Task<ActionResult<ProductDto>> ByBarcode(string barcode)
    {
        var product = await db.Products.Include(p => p.ProductType)
            .FirstOrDefaultAsync(p => p.Barcode == barcode && p.IsActive);
        return product is null ? NotFound(new { message = "Товар не знайдено" }) : Ok(Map(product));
    }

    [HttpGet("{id:guid}")]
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

        product.Name = input.Name.Trim();
        product.Article = input.Article?.Trim();
        product.Barcode = input.Barcode?.Trim();
        product.Unit = input.Unit;
        product.PurchasePrice = input.PurchasePrice;
        product.RetailPrice = input.RetailPrice;
        product.WholesalePrice = input.WholesalePrice;
        product.ProductTypeId = input.ProductTypeId;
        product.IsService = input.IsService;
        product.UpdatedAt = DateTime.UtcNow;
        priceHistory.Track(product, oldP, oldR, oldW, "manual", null);
        await db.SaveChangesAsync();
        return Ok(Map(product));
    }

    [HttpGet("types")]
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
    public async Task<ActionResult> UpdateType(Guid id, [FromBody] ProductTypeInput input)
    {
        var t = await db.ProductTypes.FindAsync(id);
        if (t is null) return NotFound();
        t.Name = input.Name.Trim();
        await db.SaveChangesAsync();
        return Ok(new { t.Id, t.Name });
    }

    [HttpDelete("types/{id:guid}")]
    public async Task<ActionResult> DeleteType(Guid id)
    {
        var t = await db.ProductTypes.FindAsync(id);
        if (t is null) return NotFound();
        t.IsActive = false;
        await db.SaveChangesAsync();
        return NoContent();
    }

    [HttpGet("{id:guid}/price")]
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
