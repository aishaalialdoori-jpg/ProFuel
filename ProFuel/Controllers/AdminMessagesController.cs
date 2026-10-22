using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ProFuel.Data;
using ProFuel.ViewModels;

namespace ProFuel.Controllers
{
    public class AdminMessagesController : AdminBaseController
    {
        private const int PageSize = 20;
        private readonly ApplicationDbContext _db;

        public AdminMessagesController(ApplicationDbContext db)
        {
            _db = db;
        }

        [HttpGet("Admin/Messages")]
        public async Task<IActionResult> Index(int page = 1)
        {
            var total = await _db.ContactMessages.CountAsync();
            var totalPages = Math.Max(1, (int)Math.Ceiling(total / (double)PageSize));
            page = Math.Clamp(page, 1, totalPages);

            var messages = await _db.ContactMessages.AsNoTracking()
                .OrderByDescending(m => m.CreatedAt)
                .Skip((page - 1) * PageSize).Take(PageSize).ToListAsync();

            return View(new AdminMessageListViewModel
            {
                Messages = messages,
                UnreadCount = await _db.ContactMessages.CountAsync(m => !m.IsRead),
                Pager = new PagerModel { Page = page, TotalPages = totalPages, Path = "/Admin/Messages" }
            });
        }

        // Opening a message marks it as read
        [HttpGet("Admin/Messages/{id:int}")]
        public async Task<IActionResult> Details(int id)
        {
            var message = await _db.ContactMessages.FirstOrDefaultAsync(m => m.Id == id);
            if (message == null) return NotFound();

            if (!message.IsRead)
            {
                message.IsRead = true;
                await _db.SaveChangesAsync();
            }
            return View(message);
        }

        [HttpPost("Admin/Messages/ToggleRead/{id:int}"), ValidateAntiForgeryToken]
        public async Task<IActionResult> ToggleRead(int id)
        {
            var message = await _db.ContactMessages.FirstOrDefaultAsync(m => m.Id == id);
            if (message == null) return NotFound();

            message.IsRead = !message.IsRead;
            await _db.SaveChangesAsync();
            return Redirect("/Admin/Messages");
        }

        [HttpPost("Admin/Messages/Delete/{id:int}"), ValidateAntiForgeryToken]
        public async Task<IActionResult> Delete(int id)
        {
            await _db.ContactMessages.Where(m => m.Id == id).ExecuteDeleteAsync();
            TempData["AdminSuccess"] = "Message deleted.";
            return Redirect("/Admin/Messages");
        }
    }
}