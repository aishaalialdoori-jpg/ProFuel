using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using ProFuel.Data;
using ProFuel.Models;

namespace ProFuel.Controllers
{
    [Authorize]
    public class ReviewsController : Controller
    {
        private readonly ApplicationDbContext _db;
        private readonly IStringLocalizer<SharedResource> _t;

        public ReviewsController(ApplicationDbContext db, IStringLocalizer<SharedResource> t)
        {
            _db = db;
            _t = t;
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Save(int productId, int rating, string? comment)
        {
            var product = await _db.Products.AsNoTracking()
                .FirstOrDefaultAsync(p => p.Id == productId && p.IsActive);
            if (product == null) return NotFound();

            var back = $"/Products/{product.Slug}#reviews";

            if (rating < 1 || rating > 5)
            {
                TempData["ReviewError"] = _t["Please choose a rating from 1 to 5."].Value;
                return Redirect(back);
            }

            comment = comment?.Trim();
            if (comment != null && comment.Length > 1000) comment = comment[..1000];
            if (string.IsNullOrWhiteSpace(comment)) comment = null;

            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;

            // One review per customer per product: saving again edits it
            var review = await _db.Reviews
                .FirstOrDefaultAsync(r => r.ProductId == productId && r.UserId == userId);

            if (review == null)
            {
                _db.Reviews.Add(new Review
                {
                    ProductId = productId,
                    UserId = userId,
                    Rating = rating,
                    Comment = comment
                });
            }
            else
            {
                review.Rating = rating;
                review.Comment = comment;
                review.CreatedAt = DateTime.UtcNow;
            }

            await _db.SaveChangesAsync();

            TempData["ReviewMessage"] = _t["Thanks! Your review was saved."].Value;
            return Redirect(back);
        }
    }
}