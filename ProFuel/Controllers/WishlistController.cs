using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ProFuel.Data;
using ProFuel.Models;

namespace ProFuel.Controllers
{
    public class WishlistController : Controller
    {
        private readonly ApplicationDbContext _db;

        public WishlistController(ApplicationDbContext db)
        {
            _db = db;
        }

        [Authorize]
        [HttpGet("Wishlist")]
        public async Task<IActionResult> Index()
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;

            var ids = await _db.WishlistItems
                .Where(w => w.UserId == userId)
                .OrderByDescending(w => w.AddedAt)
                .Select(w => w.ProductId)
                .ToListAsync();

            var products = await _db.Products.AsNoTracking()
                .Include(p => p.Images)
                .Include(p => p.Variants)
                .Include(p => p.Category)
                .Where(p => ids.Contains(p.Id) && p.IsActive)
                .AsSplitQuery()
                .ToListAsync();

            // Keep "most recently added first"
            var ordered = ids
                .Select(id => products.FirstOrDefault(p => p.Id == id))
                .Where(p => p != null)
                .Cast<Product>()
                .ToList();

            return View(ordered);
        }

        // Called by the heart button (JavaScript). Anonymous visitors get 401 and are sent to login.
        [HttpPost("Wishlist/Toggle"), ValidateAntiForgeryToken]
        public async Task<IActionResult> Toggle(int productId)
        {
            if (User.Identity?.IsAuthenticated != true) return Unauthorized();

            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;

            var exists = await _db.Products.AnyAsync(p => p.Id == productId && p.IsActive);
            if (!exists) return NotFound();

            var item = await _db.WishlistItems
                .FirstOrDefaultAsync(w => w.UserId == userId && w.ProductId == productId);

            bool wishlisted;
            if (item == null)
            {
                _db.WishlistItems.Add(new WishlistItem { UserId = userId, ProductId = productId });
                wishlisted = true;
            }
            else
            {
                _db.WishlistItems.Remove(item);
                wishlisted = false;
            }

            try
            {
                await _db.SaveChangesAsync();
            }
            catch (DbUpdateException)
            {
                // Double click at the same time: the other request already did the change
            }

            return Json(new { wishlisted });
        }
    }
}