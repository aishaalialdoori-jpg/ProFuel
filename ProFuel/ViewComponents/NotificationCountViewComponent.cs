using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ProFuel.Data;

namespace ProFuel.ViewComponents
{
    public class NotificationCountViewComponent : ViewComponent
    {
        private readonly ApplicationDbContext _db;

        public NotificationCountViewComponent(ApplicationDbContext db)
        {
            _db = db;
        }

        public async Task<IViewComponentResult> InvokeAsync()
        {
            var userId = UserClaimsPrincipal.FindFirstValue(ClaimTypes.NameIdentifier);
            var count = userId == null
                ? 0
                : await _db.Notifications.CountAsync(n => n.UserId == userId && !n.IsRead);

            return View(count);
        }
    }
}