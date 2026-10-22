using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using ProFuel.Data;
using ProFuel.Models;

namespace ProFuel.Services
{
    public interface INotificationService
    {
        // Tells the customer (bell + email) that their order status changed
        Task NotifyOrderStatusAsync(Order order, OrderStatus newStatus);

        // Tells everyone who wishlisted a product that it is available again
        Task NotifyBackInStockAsync(int productId);
    }

    public class NotificationService : INotificationService
    {
        private readonly ApplicationDbContext _db;
        private readonly IEmailService _email;
        private readonly IOrderService _orders;
        private readonly IHttpContextAccessor _http;
        private readonly IStringLocalizer<SharedResource> _t;
        private readonly ILogger<NotificationService> _logger;

        public NotificationService(ApplicationDbContext db, IEmailService email, IOrderService orders,
            IHttpContextAccessor http, IStringLocalizer<SharedResource> t, ILogger<NotificationService> logger)
        {
            _db = db;
            _email = email;
            _orders = orders;
            _http = http;
            _t = t;
            _logger = logger;
        }

        private string BaseUrl()
        {
            var request = _http.HttpContext?.Request;
            return request != null ? $"{request.Scheme}://{request.Host}" : "";
        }

        private static string LangFor(ApplicationUser? user) =>
            user?.PreferredLanguage == "ar" ? "ar-AE" : "en";

        // ---------------------------------------------------------------
        // Order status changed
        // ---------------------------------------------------------------
        public async Task NotifyOrderStatusAsync(Order order, OrderStatus newStatus)
        {
            ApplicationUser? user = null;
            if (!string.IsNullOrEmpty(order.UserId))
                user = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == order.UserId);

            // Write the texts in the customer's language
            using var culture = new CultureScope(LangFor(user));

            var message = newStatus switch
            {
                OrderStatus.Shipped => _t["Your order {0} has been shipped.", order.OrderNumber].Value,
                OrderStatus.OnTheWay => _t["Your order {0} is on the way.", order.OrderNumber].Value,
                OrderStatus.Delivered => _t["Your order {0} was delivered. Enjoy!", order.OrderNumber].Value,
                OrderStatus.Cancelled => _t["Your order {0} was cancelled.", order.OrderNumber].Value,
                _ => _t["Your order {0} is being processed.", order.OrderNumber].Value
            };

            if (user != null)
            {
                _db.Notifications.Add(new Notification
                {
                    UserId = user.Id,
                    Title = _t["Order update"].Value,
                    Message = message,
                    Link = $"/Orders/{order.OrderNumber}"
                });
                await _db.SaveChangesAsync();
            }

            // Accounts get a link to their order page, guests get their secret order link
            var link = user != null
                ? $"{BaseUrl()}/Orders/{order.OrderNumber}"
                : $"{BaseUrl()}/Checkout/Complete?t={Uri.EscapeDataString(_orders.CreateAccessToken(order))}";

            var html = EmailTemplates.Build(
                _t["Order update"].Value,
                message,
                _t["View order"].Value,
                link,
                _t["If the button doesn't work, copy and paste this link into your browser:"].Value,
                Lang.IsRtl);

            await _email.SendAsync(order.Email,
                _t["Update on your ProFuel order {0}", order.OrderNumber].Value, html);
        }

        // ---------------------------------------------------------------
        // A wishlisted product is available again
        // ---------------------------------------------------------------
        public async Task NotifyBackInStockAsync(int productId)
        {
            var product = await _db.Products.AsNoTracking()
                .FirstOrDefaultAsync(p => p.Id == productId && p.IsActive);
            if (product == null) return;

            var wishes = await _db.WishlistItems.AsNoTracking()
                .Include(w => w.User)
                .Where(w => w.ProductId == productId)
                .Take(200)
                .ToListAsync();

            var emails = new List<(string To, string Subject, string Html)>();

            foreach (var wish in wishes)
            {
                var user = wish.User;
                if (user == null) continue;

                using var culture = new CultureScope(LangFor(user));

                var name = Lang.Pick(product.Name, product.NameAr);
                var message = _t["{0} is back in stock.", name].Value;

                _db.Notifications.Add(new Notification
                {
                    UserId = user.Id,
                    Title = _t["Back in stock"].Value,
                    Message = message,
                    Link = $"/Products/{product.Slug}"
                });

                if (!string.IsNullOrWhiteSpace(user.Email))
                {
                    var html = EmailTemplates.Build(
                        _t["Good news!"].Value,
                        message,
                        _t["View product"].Value,
                        $"{BaseUrl()}/Products/{product.Slug}",
                        _t["If the button doesn't work, copy and paste this link into your browser:"].Value,
                        Lang.IsRtl);

                    emails.Add((user.Email, _t["{0} is back in stock at ProFuel", name].Value, html));
                }
            }

            await _db.SaveChangesAsync();

            foreach (var mail in emails)
                await _email.SendAsync(mail.To, mail.Subject, mail.Html);

            _logger.LogInformation("Back-in-stock notices sent for {Product}: {Count}", product.Slug, wishes.Count);
        }
    }
}