using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ProFuel.Data;
using ProFuel.Models;
using ProFuel.ViewModels;

namespace ProFuel.Controllers
{
    public class AdminUsersController : AdminBaseController
    {
        private const int PageSize = 20;

        private readonly ApplicationDbContext _db;
        private readonly UserManager<ApplicationUser> _userManager;

        public AdminUsersController(ApplicationDbContext db, UserManager<ApplicationUser> userManager)
        {
            _db = db;
            _userManager = userManager;
        }

        [HttpGet("Admin/Users")]
        public async Task<IActionResult> Index(string? q, int page = 1)
        {
            var query = _db.Users.AsNoTracking().AsQueryable();
            if (!string.IsNullOrWhiteSpace(q))
            {
                var term = q.Trim();
                query = query.Where(u => u.Email!.Contains(term) || u.FullName.Contains(term));
            }

            var total = await query.CountAsync();
            var totalPages = Math.Max(1, (int)Math.Ceiling(total / (double)PageSize));
            page = Math.Clamp(page, 1, totalPages);

            var users = await query.OrderByDescending(u => u.CreatedAt)
                .Skip((page - 1) * PageSize).Take(PageSize).ToListAsync();
            var ids = users.Select(u => u.Id).ToList();

            var roleRows = await (from ur in _db.UserRoles
                                  join r in _db.Roles on ur.RoleId equals r.Id
                                  where ids.Contains(ur.UserId)
                                  select new { ur.UserId, r.Name }).ToListAsync();

            var orderCounts = await _db.Orders.AsNoTracking()
                .Where(o => o.UserId != null && ids.Contains(o.UserId))
                .GroupBy(o => o.UserId!)
                .Select(g => new { UserId = g.Key, Count = g.Count() })
                .ToListAsync();

            var rows = users.Select(u => new AdminUserRow
            {
                User = u,
                Roles = roleRows.Where(r => r.UserId == u.Id).Select(r => r.Name!).ToList(),
                OrderCount = orderCounts.FirstOrDefault(o => o.UserId == u.Id)?.Count ?? 0
            }).ToList();

            return View(new AdminUserListViewModel
            {
                Rows = rows,
                Search = q,
                CurrentUserId = _userManager.GetUserId(User) ?? "",
                Pager = new PagerModel
                {
                    Page = page,
                    TotalPages = totalPages,
                    Path = "/Admin/Users",
                    Query = string.IsNullOrWhiteSpace(q) ? "" : "q=" + Uri.EscapeDataString(q.Trim())
                }
            });
        }

        [HttpPost("Admin/Users/ToggleAdmin/{id}"), ValidateAntiForgeryToken]
        public async Task<IActionResult> ToggleAdmin(string id)
        {
            var user = await _userManager.FindByIdAsync(id);
            if (user == null) return NotFound();

            if (user.Id == _userManager.GetUserId(User))
            {
                TempData["AdminError"] = "You can't change your own role.";
                return Redirect("/Admin/Users");
            }

            if (await _userManager.IsInRoleAsync(user, "Admin"))
            {
                var admins = await _userManager.GetUsersInRoleAsync("Admin");
                if (admins.Count <= 1)
                {
                    TempData["AdminError"] = "The last admin can't be removed.";
                    return Redirect("/Admin/Users");
                }

                await _userManager.RemoveFromRoleAsync(user, "Admin");
                if (!await _userManager.IsInRoleAsync(user, "Customer"))
                    await _userManager.AddToRoleAsync(user, "Customer");
                TempData["AdminSuccess"] = $"{user.Email} is no longer an admin.";
            }
            else
            {
                await _userManager.AddToRoleAsync(user, "Admin");
                TempData["AdminSuccess"] = $"{user.Email} is now an admin.";
            }

            // makes the change reach the person's open sessions
            await _userManager.UpdateSecurityStampAsync(user);
            return Redirect("/Admin/Users");
        }
    }
}