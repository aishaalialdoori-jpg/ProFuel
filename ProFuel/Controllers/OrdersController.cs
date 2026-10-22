using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ProFuel.Data;
using ProFuel.Models;
using ProFuel.Services;
using ProFuel.ViewModels;

namespace ProFuel.Controllers
{
    [Authorize]
    public class OrdersController : Controller
    {
        private const int PageSize = 10;

        private readonly ApplicationDbContext _db;
        private readonly IOrderService _orders;

        public OrdersController(ApplicationDbContext db, IOrderService orders)
        {
            _db = db;
            _orders = orders;
        }

        private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        private string? UserEmail => User.FindFirstValue(ClaimTypes.Email);

        // ---------------------------------------------------------------
        // My orders
        // ---------------------------------------------------------------
        [HttpGet("Orders")]
        public async Task<IActionResult> Index(int page = 1)
        {
            var userId = UserId;
            var email = UserEmail;

            // Orders made while logged in, plus guest orders made with my confirmed email
            var query = _db.Orders.AsNoTracking()
                .Where(o => o.UserId == userId || (email != null && o.Email == email));

            var total = await query.CountAsync();
            var totalPages = Math.Max(1, (int)Math.Ceiling(total / (double)PageSize));
            page = Math.Clamp(page, 1, totalPages);

            var orders = await query
                .Include(o => o.Items)
                .OrderByDescending(o => o.CreatedAt)
                .Skip((page - 1) * PageSize)
                .Take(PageSize)
                .ToListAsync();

            return View(new OrderListViewModel
            {
                Orders = orders,
                Page = page,
                TotalPages = totalPages,
                TotalCount = total
            });
        }

        // ---------------------------------------------------------------
        // One order with the tracker
        // ---------------------------------------------------------------
        [HttpGet("Orders/{orderNumber}")]
        public async Task<IActionResult> Details(string orderNumber)
        {
            var order = await _db.Orders.AsNoTracking()
                .Include(o => o.Items)
                .FirstOrDefaultAsync(o => o.OrderNumber == orderNumber);

            // Not found and "not yours" look the same, so order numbers can't be probed
            if (order == null || !CanSee(order)) return NotFound();

            var token = Uri.EscapeDataString(_orders.CreateAccessToken(order));

            return View(new OrderDetailsViewModel
            {
                Order = order,
                InvoiceUrl = Url.Content("~/Invoice") + "?t=" + token,
                PayUrl = Url.Content("~/Checkout/Pay") + "?t=" + token,
                CanPay = order.PaymentMethod == PaymentMethod.Card &&
                         order.PaymentStatus == PaymentStatus.Pending &&
                         order.Status != OrderStatus.Cancelled
            });
        }

        private bool CanSee(Order order)
        {
            if (User.IsInRole("Admin")) return true;
            if (order.UserId == UserId) return true;
            return UserEmail != null &&
                   string.Equals(order.Email, UserEmail, StringComparison.OrdinalIgnoreCase);
        }
    }
}