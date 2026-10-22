using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ProFuel.Data;
using ProFuel.Models;
using ProFuel.ViewModels;

namespace ProFuel.Controllers
{
    public class AdminController : AdminBaseController
    {
        private readonly ApplicationDbContext _db;
        private readonly StoreSettings _store;

        public AdminController(ApplicationDbContext db, IOptions<StoreSettings> store)
        {
            _db = db;
            _store = store.Value;
        }

        [HttpGet("Admin")]
        public async Task<IActionResult> Index()
        {
            // "Sales" = orders that are not cancelled and are paid (card) or cash on delivery
            var counted = _db.Orders.AsNoTracking().Where(o =>
                o.Status != OrderStatus.Cancelled &&
                (o.PaymentStatus == PaymentStatus.Paid || o.PaymentMethod == PaymentMethod.CashOnDelivery));

            var since30 = DateTime.UtcNow.AddDays(-30);
            var last30 = counted.Where(o => o.CreatedAt >= since30);

            var vm = new AdminDashboardViewModel
            {
                Sales30 = await last30.SumAsync(o => (decimal?)o.Total) ?? 0,
                Vat30 = await last30.SumAsync(o => (decimal?)o.VatAmount) ?? 0,
                Orders30 = await last30.CountAsync(),
                SalesAll = await counted.SumAsync(o => (decimal?)o.Total) ?? 0,
                OrdersAll = await counted.CountAsync(),
                ToProcess = await counted.CountAsync(o => o.Status == OrderStatus.Processing),
                CancelledCount = await _db.Orders.CountAsync(o => o.Status == OrderStatus.Cancelled),
                LowStockThreshold = _store.LowStockThreshold
            };

            // Customers = users with the Customer role
            vm.Customers = await _db.UserRoles
                .Join(_db.Roles.Where(r => r.Name == "Customer"), ur => ur.RoleId, r => r.Id, (ur, r) => ur)
                .CountAsync();

            var statusCounts = await counted
                .GroupBy(o => o.Status)
                .Select(g => new { Status = g.Key, Count = g.Count() })
                .ToListAsync();
            foreach (var s in statusCounts) vm.ByStatus[s.Status] = s.Count;

            // Sales per day, last 14 days (UAE time = UTC + 4)
            var firstDay = DateTime.UtcNow.AddHours(4).Date.AddDays(-13);
            var fromUtc = firstDay.AddHours(-4);
            var recent = await counted.Where(o => o.CreatedAt >= fromUtc)
                .Select(o => new { o.CreatedAt, o.Total })
                .ToListAsync();

            for (var i = 0; i < 14; i++)
            {
                var day = firstDay.AddDays(i);
                vm.Days.Add(new DayPoint
                {
                    Date = day,
                    Total = recent.Where(o => o.CreatedAt.AddHours(4).Date == day).Sum(o => o.Total)
                });
            }

            vm.TopProducts = await _db.Products.AsNoTracking()
                .Where(p => p.SalesCount > 0)
                .OrderByDescending(p => p.SalesCount)
                .Take(5)
                .ToListAsync();

            var threshold = _store.LowStockThreshold;
            vm.LowStock = await _db.ProductVariants.AsNoTracking()
                .Where(v => v.IsActive && v.Product!.IsActive && v.StockQuantity <= threshold)
                .OrderBy(v => v.StockQuantity).ThenBy(v => v.Product!.Name)
                .Take(30)
                .Select(v => new LowStockItem
                {
                    ProductId = v.ProductId,
                    ProductName = v.Product!.Name,
                    Size = v.Size,
                    Sku = v.Sku,
                    Stock = v.StockQuantity
                })
                .ToListAsync();

            vm.Latest = await _db.Orders.AsNoTracking()
                .OrderByDescending(o => o.CreatedAt)
                .Take(6)
                .ToListAsync();

            return View(vm);
        }
    }
}