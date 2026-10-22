using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ProFuel.Data;
using ProFuel.Models;
using ProFuel.Services;
using ProFuel.ViewModels;

namespace ProFuel.Controllers
{
    public class AdminOrdersController : AdminBaseController
    {
        private const int PageSize = 20;

        private readonly ApplicationDbContext _db;
        private readonly IOrderService _orders;
        private readonly IPaymentGateway _gateway;
        private readonly INotificationService _notifications;

        public AdminOrdersController(ApplicationDbContext db, IOrderService orders,
            IPaymentGateway gateway, INotificationService notifications)
        {
            _db = db;
            _orders = orders;
            _gateway = gateway;
            _notifications = notifications;
        }

        // ---------------------------------------------------------------
        // List
        // ---------------------------------------------------------------
        [HttpGet("Admin/Orders")]
        public async Task<IActionResult> Index(string? q, string? status, string? payment, int page = 1)
        {
            var query = _db.Orders.AsNoTracking().AsQueryable();

            if (!string.IsNullOrWhiteSpace(q))
            {
                var term = q.Trim();
                query = query.Where(o => o.OrderNumber.Contains(term) || o.Email.Contains(term) ||
                                         o.FirstName.Contains(term) || o.LastName.Contains(term) ||
                                         o.Phone.Contains(term));
            }
            if (Enum.TryParse<OrderStatus>(status, true, out var parsedStatus))
                query = query.Where(o => o.Status == parsedStatus);
            if (Enum.TryParse<PaymentStatus>(payment, true, out var parsedPayment))
                query = query.Where(o => o.PaymentStatus == parsedPayment);

            var total = await query.CountAsync();
            var totalPages = Math.Max(1, (int)Math.Ceiling(total / (double)PageSize));
            page = Math.Clamp(page, 1, totalPages);

            var orders = await query.OrderByDescending(o => o.CreatedAt)
                .Skip((page - 1) * PageSize).Take(PageSize).ToListAsync();

            var parts = new List<string>();
            if (!string.IsNullOrWhiteSpace(q)) parts.Add("q=" + Uri.EscapeDataString(q.Trim()));
            if (!string.IsNullOrWhiteSpace(status)) parts.Add("status=" + Uri.EscapeDataString(status));
            if (!string.IsNullOrWhiteSpace(payment)) parts.Add("payment=" + Uri.EscapeDataString(payment));

            return View(new AdminOrderListViewModel
            {
                Orders = orders,
                Search = q,
                Status = status,
                Payment = payment,
                TotalCount = total,
                Pager = new PagerModel
                {
                    Page = page,
                    TotalPages = totalPages,
                    Path = "/Admin/Orders",
                    Query = string.Join("&", parts)
                }
            });
        }

        // ---------------------------------------------------------------
        // One order
        // ---------------------------------------------------------------
        [HttpGet("Admin/Orders/{orderNumber}")]
        public async Task<IActionResult> Details(string orderNumber)
        {
            var order = await _db.Orders.AsNoTracking().Include(o => o.Items)
                .FirstOrDefaultAsync(o => o.OrderNumber == orderNumber);
            if (order == null) return NotFound();

            return View(new AdminOrderDetailsViewModel
            {
                Order = order,
                InvoiceUrl = "/Invoice?t=" + Uri.EscapeDataString(_orders.CreateAccessToken(order))
            });
        }

        // ---------------------------------------------------------------
        // Change status / delivery date / payment
        // ---------------------------------------------------------------
        [HttpPost("Admin/Orders/{orderNumber}/Update"), ValidateAntiForgeryToken]
        public async Task<IActionResult> Update(string orderNumber, OrderStatus status,
            DateTime? estimatedDelivery, PaymentStatus paymentStatus, bool notify = true)
        {
            var order = await _db.Orders.Include(o => o.Items)
                .FirstOrDefaultAsync(o => o.OrderNumber == orderNumber);
            if (order == null) return NotFound();

            var back = $"/Admin/Orders/{order.OrderNumber}";
            var oldStatus = order.Status;

            if (oldStatus == OrderStatus.Cancelled && status != OrderStatus.Cancelled)
            {
                TempData["AdminError"] = "A cancelled order can't be reopened (its stock was already returned). Ask the customer to place a new order.";
                return Redirect(back);
            }

            // ----- cancel: stop the payment and give the stock back -----
            if (status == OrderStatus.Cancelled && oldStatus != OrderStatus.Cancelled)
            {
                if (order.PaymentMethod == PaymentMethod.Card && order.PaymentStatus == PaymentStatus.Pending &&
                    !string.IsNullOrEmpty(order.PaymentReference) && _gateway.IsConfigured)
                {
                    await _gateway.CancelIntentAsync(order.PaymentReference);
                }

                // only one request can win this switch, so the stock is returned once
                var flipped = await _db.Orders
                    .Where(o => o.Id == order.Id && o.Status != OrderStatus.Cancelled)
                    .ExecuteUpdateAsync(s => s.SetProperty(o => o.Status, OrderStatus.Cancelled));

                if (flipped == 1)
                {
                    foreach (var item in order.Items)
                    {
                        var variantId = item.ProductVariantId;
                        var quantity = item.Quantity;
                        await _db.ProductVariants.Where(v => v.Id == variantId)
                            .ExecuteUpdateAsync(s => s.SetProperty(v => v.StockQuantity, v => v.StockQuantity + quantity));
                    }
                }

                if (order.PaymentMethod == PaymentMethod.Card && order.PaymentStatus == PaymentStatus.Pending)
                {
                    await _db.Orders.Where(o => o.Id == order.Id)
                        .ExecuteUpdateAsync(s => s.SetProperty(o => o.PaymentStatus, PaymentStatus.Failed));
                }

                order.Status = OrderStatus.Cancelled;

                if (order.PaymentMethod == PaymentMethod.Card && order.PaymentStatus == PaymentStatus.Paid)
                {
                    TempData["AdminWarning"] =
                        "This card order was already paid. Refund it in the Stripe Dashboard (Payments), then set the payment status here to Refunded.";
                }
                TempData["AdminSuccess"] = "Order cancelled and the stock was returned.";
            }
            else
            {
                order.Status = status;

                if (estimatedDelivery.HasValue)
                    order.EstimatedDeliveryDate = estimatedDelivery.Value.Date;

                // payment status rules
                if (order.PaymentMethod == PaymentMethod.CashOnDelivery)
                {
                    if (status == OrderStatus.Delivered)
                        order.PaymentStatus = PaymentStatus.Paid;          // the cash is collected on delivery
                    else if (paymentStatus == PaymentStatus.Paid || paymentStatus == PaymentStatus.Pending)
                        order.PaymentStatus = paymentStatus;
                }
                else if (paymentStatus == PaymentStatus.Refunded && order.PaymentStatus == PaymentStatus.Paid)
                {
                    order.PaymentStatus = PaymentStatus.Refunded;          // you refunded it in Stripe
                }

                await _db.SaveChangesAsync();
                TempData["AdminSuccess"] = "Order updated.";
            }

            // a refund or payment change on an already cancelled order
            if (order.Status == OrderStatus.Cancelled && oldStatus == OrderStatus.Cancelled &&
                paymentStatus == PaymentStatus.Refunded && order.PaymentStatus == PaymentStatus.Paid)
            {
                order.PaymentStatus = PaymentStatus.Refunded;
                await _db.SaveChangesAsync();
                TempData["AdminSuccess"] = "Payment marked as refunded.";
            }

            if (notify && order.Status != oldStatus)
                await _notifications.NotifyOrderStatusAsync(order, order.Status);

            return Redirect(back);
        }
    }
}