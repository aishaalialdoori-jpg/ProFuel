using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ProFuel.Data;
using ProFuel.ViewModels;

namespace ProFuel.Controllers
{
    public class AdminReviewsController : AdminBaseController
    {
        private const int PageSize = 20;
        private readonly ApplicationDbContext _db;

        public AdminReviewsController(ApplicationDbContext db)
        {
            _db = db;
        }

        [HttpGet("Admin/Reviews")]
        public async Task<IActionResult> Index(int page = 1)
        {
            var total = await _db.Reviews.CountAsync();
            var totalPages = Math.Max(1, (int)Math.Ceiling(total / (double)PageSize));
            page = Math.Clamp(page, 1, totalPages);

            var rows = await _db.Reviews.AsNoTracking()
                .OrderByDescending(r => r.CreatedAt)
                .Skip((page - 1) * PageSize).Take(PageSize)
                .Select(r => new AdminReviewRow
                {
                    Review = r,
                    ProductName = r.Product!.Name,
                    ProductSlug = r.Product!.Slug,
                    Reviewer = r.User!.FullName != "" ? r.User.FullName : r.User.Email!
                })
                .ToListAsync();

            return View(new AdminReviewListViewModel
            {
                Rows = rows,
                Pager = new PagerModel { Page = page, TotalPages = totalPages, Path = "/Admin/Reviews" }
            });
        }

        // Hidden reviews disappear from the product page (but are kept)
        [HttpPost("Admin/Reviews/Toggle/{id:int}"), ValidateAntiForgeryToken]
        public async Task<IActionResult> Toggle(int id)
        {
            var review = await _db.Reviews.FirstOrDefaultAsync(r => r.Id == id);
            if (review == null) return NotFound();

            review.IsApproved = !review.IsApproved;
            await _db.SaveChangesAsync();
            TempData["AdminSuccess"] = review.IsApproved ? "Review is visible." : "Review is hidden.";
            return Redirect("/Admin/Reviews");
        }

        [HttpPost("Admin/Reviews/Delete/{id:int}"), ValidateAntiForgeryToken]
        public async Task<IActionResult> Delete(int id)
        {
            await _db.Reviews.Where(r => r.Id == id).ExecuteDeleteAsync();
            TempData["AdminSuccess"] = "Review deleted.";
            return Redirect("/Admin/Reviews");
        }
    }
}