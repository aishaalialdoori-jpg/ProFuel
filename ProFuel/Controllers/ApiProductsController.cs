using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ProFuel.Data;

namespace ProFuel.Controllers
{
    // Read-only JSON API:  GET /api/products   and   GET /api/products/{slug}
    [ApiController]
    [Route("api/products")]
    public class ApiProductsController : ControllerBase
    {
        private readonly ApplicationDbContext _db;

        public ApiProductsController(ApplicationDbContext db)
        {
            _db = db;
        }

        // /api/products?q=choc&category=sweet&page=1&pageSize=12
        [HttpGet]
        public async Task<IActionResult> List([FromQuery] string? q, [FromQuery] string? category,
            [FromQuery] int page = 1, [FromQuery] int pageSize = 12)
        {
            page = Math.Max(1, page);
            pageSize = Math.Clamp(pageSize, 1, 50);

            var query = _db.Products.AsNoTracking().Where(p => p.IsActive);

            if (!string.IsNullOrWhiteSpace(q))
            {
                var term = q.Trim();
                query = query.Where(p => p.Name.Contains(term) || (p.NameAr != null && p.NameAr.Contains(term)));
            }
            if (!string.IsNullOrWhiteSpace(category))
                query = query.Where(p => p.Category!.Slug == category);

            var total = await query.CountAsync();

            var items = await query
                .OrderBy(p => p.Name)
                .Skip((page - 1) * pageSize).Take(pageSize)
                .Select(p => new
                {
                    p.Id,
                    p.Slug,
                    p.Name,
                    p.NameAr,
                    Category = p.Category!.Name,
                    p.IsFeatured,
                    Currency = "AED",
                    FromPrice = p.Variants.Where(v => v.IsActive).Min(v => (decimal?)v.Price),
                    InStock = p.Variants.Any(v => v.IsActive && v.StockQuantity > 0),
                    Image = p.Images.OrderBy(i => i.SortOrder).Select(i => i.ImageUrl).FirstOrDefault()
                })
                .ToListAsync();

            return Ok(new { page, pageSize, total, items });
        }

        [HttpGet("{slug}")]
        public async Task<IActionResult> Get(string slug)
        {
            var product = await _db.Products.AsNoTracking()
                .Where(p => p.IsActive && p.Slug == slug)
                .Select(p => new
                {
                    p.Id,
                    p.Slug,
                    p.Name,
                    p.NameAr,
                    Category = p.Category!.Name,
                    p.Description,
                    p.Ingredients,
                    Allergens = p.AllergenInfo,
                    p.IsVegetarian,
                    p.IsVegan,
                    p.IsGlutenFree,
                    Nutrition = new
                    {
                        ProteinGrams = p.ProteinPerServing,
                        p.Calories,
                        CarbsGrams = p.CarbsGrams,
                        FatGrams = p.FatGrams
                    },
                    Currency = "AED",
                    PricesIncludeVat = false,
                    Variants = p.Variants.Where(v => v.IsActive).OrderBy(v => v.Price)
                        .Select(v => new { v.Id, v.Size, v.Sku, v.Price, InStock = v.StockQuantity > 0 }),
                    Images = p.Images.OrderBy(i => i.SortOrder).Select(i => i.ImageUrl)
                })
                .FirstOrDefaultAsync();

            return product == null ? NotFound() : Ok(product);
        }
    }
}