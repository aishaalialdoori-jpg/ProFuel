using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ProFuel.Data;

namespace ProFuel.Controllers
{
    [Authorize]
    public class NotificationsController : Controller
    {
        private readonly ApplicationDbContext _db;

        public NotificationsController(ApplicationDbContext db)
        {
            _db = db;
        }

        private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

        [HttpGet("Notifications")]
        public async Task<IActionResult> Index()
        {
            var userId = UserId;
            var items = await _db.Notifications.AsNoTracking()
                .Where(n => n.UserId == userId)
                .OrderByDescending(n => n.CreatedAt)
                .Take(50)
                .ToListAsync();

            return View(items);
        }

        // Clicking a notification marks it as read and goes to its page
        [HttpGet("Notifications/Open/{id:int}")]
        public async Task<IActionResult> Open(int id)
        {
            var userId = UserId;
            var item = await _db.Notifications.FirstOrDefaultAsync(n => n.Id == id && n.UserId == userId);
            if (item == null) return RedirectToAction(nameof(Index));

            if (!item.IsRead)
            {
                item.IsRead = true;
                await _db.SaveChangesAsync();
            }

            // Only go to pages on our own site
            if (!string.IsNullOrEmpty(item.Link) && Url.IsLocalUrl(item.Link))
                return LocalRedirect(item.Link);

            return RedirectToAction(nameof(Index));
        }

        [HttpPost("Notifications/MarkAllRead"), ValidateAntiForgeryToken]
        public async Task<IActionResult> MarkAllRead()
        {
            var userId = UserId;
            await _db.Notifications
                .Where(n => n.UserId == userId && !n.IsRead)
                .ExecuteUpdateAsync(s => s.SetProperty(n => n.IsRead, true));

            return RedirectToAction(nameof(Index));
        }
    }
}