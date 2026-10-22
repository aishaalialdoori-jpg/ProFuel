using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ProFuel.Data;
using ProFuel.Models;
using ProFuel.ViewModels;

namespace ProFuel.Controllers
{
    public class ProductsController : Controller
    {
        private const int PageSize = 8;
        private static readonly string[] ValidSorts = { "featured", "bestselling", "price-asc", "price-desc" };

        private readonly ApplicationDbContext _db;

        public ProductsController(ApplicationDbContext db)
        {
            _db = db;
        }

        // ---------------------------------------------------------------
        // Catalog
        // ---------------------------------------------------------------
        [HttpGet("Products")]
        public async Task<IActionResult> Index([FromQuery] ProductQuery query)
        {
            if (!ValidSorts.Contains(query.Sort)) query.Sort = "featured";
            if (query.Page < 1) query.Page = 1;

            var filtered = ApplyFilters(query);

            var total = await filtered.CountAsync();
            var totalPages = Math.Max(1, (int)Math.Ceiling(total / (double)PageSize));
            if (query.Page > totalPages) query.Page = totalPages;

            var products = await ApplySort(filtered, query.Sort)
                .Include(p => p.Images)
                .Include(p => p.Variants)
                .Include(p => p.Category)
                .AsSplitQuery()
                .Skip((query.Page - 1) * PageSize)
                .Take(PageSize)
                .ToListAsync();

            var highest = await _db.ProductVariants
                .Where(v => v.IsActive && v.Product!.IsActive)
                .MaxAsync(v => (decimal?)v.Price) ?? 0m;

            var vm = new ProductListViewModel
            {
                Query = query,
                Products = products,
                Categories = await _db.Categories.AsNoTracking().OrderBy(c => c.Id).ToListAsync(),
                TotalCount = total,
                Page = query.Page,
                TotalPages = totalPages,
                PageSize = PageSize,
                HighestPrice = highest
            };

            return View(vm);
        }

        // Used by the "See X items" button to update the number while filters change
        [HttpGet("Products/Count")]
        public async Task<IActionResult> Count([FromQuery] ProductQuery query)
        {
            var count = await ApplyFilters(query).CountAsync();
            return Json(new { count });
        }

        // ---------------------------------------------------------------
        // Product details
        // ---------------------------------------------------------------
        [HttpGet("Products/{slug}")]
        public async Task<IActionResult> Details(string slug)
        {
            var product = await _db.Products.AsNoTracking()
                .Include(p => p.Category)
                .Include(p => p.Images)
                .Include(p => p.Variants)
                .AsSplitQuery()
                .FirstOrDefaultAsync(p => p.Slug == slug && p.IsActive);

            if (product == null) return NotFound();

            var reviews = await _db.Reviews.AsNoTracking()
                .Include(r => r.User)
                .Where(r => r.ProductId == product.Id && r.IsApproved)
                .OrderByDescending(r => r.CreatedAt)
                .ToListAsync();

            var sameCategory = await _db.Products.AsNoTracking()
                .Where(p => p.IsActive && p.CategoryId == product.CategoryId)
                .OrderBy(p => p.Id)
                .ToListAsync();

            // Same type first, then best sellers
            var related = await _db.Products.AsNoTracking()
                .Include(p => p.Images)
                .Include(p => p.Variants)
                .Include(p => p.Category)
                .Where(p => p.IsActive && p.Id != product.Id)
                .OrderByDescending(p => p.CategoryId == product.CategoryId ? 1 : 0)
                .ThenByDescending(p => p.SalesCount)
                .ThenBy(p => p.Name)
                .Take(4)
                .AsSplitQuery()
                .ToListAsync();

            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var isWishlisted = false;
            Review? myReview = null;
            if (userId != null)
            {
                isWishlisted = await _db.WishlistItems
                    .AnyAsync(w => w.UserId == userId && w.ProductId == product.Id);
                myReview = await _db.Reviews.AsNoTracking()
                    .FirstOrDefaultAsync(r => r.UserId == userId && r.ProductId == product.Id);
            }

            var vm = new ProductDetailsViewModel
            {
                Product = product,
                SameCategory = sameCategory,
                Related = related,
                Reviews = reviews,
                ReviewCount = reviews.Count,
                AverageRating = reviews.Count > 0 ? reviews.Average(r => r.Rating) : 0,
                IsWishlisted = isWishlisted,
                MyReview = myReview
            };

            return View(vm);
        }

        // ---------------------------------------------------------------
        // Helpers
        // ---------------------------------------------------------------
        private IQueryable<Product> ApplyFilters(ProductQuery q)
        {
            var query = _db.Products.AsNoTracking().Where(p => p.IsActive);

            if (!string.IsNullOrWhiteSpace(q.Search))
            {
                var term = q.Search.Trim();
                query = query.Where(p => p.Name.Contains(term) ||
                                         (p.NameAr != null && p.NameAr.Contains(term)));
            }

            if (q.Category.Count > 0)
            {
                var slugs = q.Category;
                query = query.Where(p => slugs.Contains(p.Category!.Slug));
            }

            if (q.MinPrice.HasValue || q.MaxPrice.HasValue)
            {
                var min = q.MinPrice ?? 0m;
                var max = q.MaxPrice ?? 1_000_000m;
                query = query.Where(p => p.Variants.Any(v => v.IsActive && v.Price >= min && v.Price <= max));
            }

            if (q.InStock && !q.OutOfStock)
            {
                query = query.Where(p => p.Variants.Any(v => v.IsActive && v.StockQuantity > 0));
            }
            else if (q.OutOfStock && !q.InStock)
            {
                query = query.Where(p => !p.Variants.Any(v => v.IsActive && v.StockQuantity > 0));
            }

            return query;
        }

        private static IOrderedQueryable<Product> ApplySort(IQueryable<Product> query, string sort)
        {
            return sort switch
            {
                "bestselling" => query.OrderByDescending(p => p.SalesCount).ThenBy(p => p.Name),
                "price-asc" => query
                    .OrderBy(p => p.Variants.Where(v => v.IsActive).Min(v => (decimal?)v.Price))
                    .ThenBy(p => p.Name),
                "price-desc" => query
                    .OrderByDescending(p => p.Variants.Where(v => v.IsActive).Min(v => (decimal?)v.Price))
                    .ThenBy(p => p.Name),
                _ => query.OrderByDescending(p => p.IsFeatured).ThenBy(p => p.Id)
            };
        }
    }
}