using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using ProFuel.Data;
using ProFuel.Models;
using ProFuel.ViewModels;

namespace ProFuel.Services
{
    public class InsufficientStockException : Exception
    {
        public string ProductName { get; }

        public InsufficientStockException(string productName)
            : base($"Not enough stock for {productName}")
        {
            ProductName = productName;
        }
    }

    public interface IOrderService
    {
        CheckoutTotals CalculateTotals(CartViewModel cart, ShippingRegion? region);
        Task<Order> CreateOrderAsync(CheckoutForm form, CartViewModel cart, string? userId, DiscountCode? discount);
        string CreateAccessToken(Order order);
        Task<Order?> GetByTokenAsync(string? token);
        Task SetPaymentReferenceAsync(int orderId, string reference);
        Task<bool> MarkPaidAsync(string orderNumber, long amountMinor, string currency, string? lang);
        Task FinalizeAsync(Order order, string? lang);
        Task CancelStaleCardOrdersAsync();
    }

    public class OrderService : IOrderService
    {
        private readonly ApplicationDbContext _db;
        private readonly IPaymentGateway _gateway;
        private readonly IEmailService _email;
        private readonly StoreSettings _store;
        private readonly IDataProtector _protector;
        private readonly IHttpContextAccessor _http;
        private readonly IStringLocalizer<SharedResource> _t;
        private readonly ILogger<OrderService> _logger;

        public OrderService(ApplicationDbContext db, IPaymentGateway gateway, IEmailService email,
            IOptions<StoreSettings> store, IDataProtectionProvider protection, IHttpContextAccessor http,
            IStringLocalizer<SharedResource> t, ILogger<OrderService> logger)
        {
            _db = db;
            _gateway = gateway;
            _email = email;
            _store = store.Value;
            _protector = protection.CreateProtector("ProFuel.OrderAccess");
            _http = http;
            _t = t;
            _logger = logger;
        }

        // ---------------------------------------------------------------
        // Money (the only place where shipping, VAT and total are calculated)
        // ---------------------------------------------------------------
        public CheckoutTotals CalculateTotals(CartViewModel cart, ShippingRegion? region)
        {
            var shipping = ShippingRegions.Cost(region, _store);
            var taxable = Math.Max(0, cart.Subtotal - cart.DiscountAmount) + shipping;
            var vat = Math.Round(taxable * _store.VatRate, 2, MidpointRounding.AwayFromZero);

            return new CheckoutTotals
            {
                Subtotal = cart.Subtotal,
                Discount = cart.DiscountAmount,
                Shipping = shipping,
                Taxable = taxable,
                Vat = vat,
                Total = taxable + vat
            };
        }

        // ---------------------------------------------------------------
        // Create the order and reserve the stock (all or nothing)
        // ---------------------------------------------------------------
        public async Task<Order> CreateOrderAsync(CheckoutForm form, CartViewModel cart, string? userId, DiscountCode? discount)
        {
            var region = ShippingRegions.Find(form.Emirate)!;
            var totals = CalculateTotals(cart, region);

            var billingDifferent = form.BillingOption == "different";
            var billingRegion = billingDifferent ? ShippingRegions.Find(form.BillingEmirate) : null;
            var days = _store.EstimatedDeliveryDays + (region.IsWestern ? _store.WesternExtraDays : 0);

            Order? order = null;

            var strategy = _db.Database.CreateExecutionStrategy();
            await strategy.ExecuteAsync(async () =>
            {
                _db.ChangeTracker.Clear();
                await using var transaction = await _db.Database.BeginTransactionAsync();

                order = new Order
                {
                    OrderNumber = await NewOrderNumberAsync(),
                    UserId = userId,
                    Email = form.Email.Trim(),
                    Phone = form.Phone.Trim(),
                    FirstName = form.FirstName.Trim(),
                    LastName = form.LastName.Trim(),
                    Address = form.Address.Trim(),
                    Apartment = string.IsNullOrWhiteSpace(form.Apartment) ? null : form.Apartment.Trim(),
                    City = form.City.Trim(),
                    Emirate = region.English,
                    Country = "United Arab Emirates",
                    BillingSameAsShipping = !billingDifferent,
                    BillingAddress = billingDifferent ? form.BillingAddress?.Trim() : null,
                    BillingCity = billingDifferent ? form.BillingCity?.Trim() : null,
                    BillingEmirate = billingRegion?.English,
                    Subtotal = totals.Subtotal,
                    DiscountAmount = totals.Discount,
                    ShippingCost = totals.Shipping,
                    VatAmount = totals.Vat,
                    Total = totals.Total,
                    DiscountCodeId = discount?.Id,
                    PaymentMethod = form.PaymentMethod == "Cod" ? PaymentMethod.CashOnDelivery : PaymentMethod.Card,
                    PaymentStatus = PaymentStatus.Pending,
                    Status = OrderStatus.Processing,
                    CreatedAt = DateTime.UtcNow,
                    EstimatedDeliveryDate = DateTime.UtcNow.Date.AddDays(days),
                    Items = cart.Lines.Select(l => new OrderItem
                    {
                        ProductVariantId = l.VariantId,
                        ProductName = l.Name,
                        VariantName = l.Size,
                        UnitPrice = l.UnitPrice,
                        Quantity = l.Quantity,
                        LineTotal = l.LineTotal
                    }).ToList()
                };

                // Take the stock. If any item is short, nothing is taken.
                foreach (var item in order.Items)
                {
                    var variantId = item.ProductVariantId;
                    var quantity = item.Quantity;

                    var rows = await _db.ProductVariants
                        .Where(v => v.Id == variantId && v.StockQuantity >= quantity)
                        .ExecuteUpdateAsync(s => s.SetProperty(v => v.StockQuantity, v => v.StockQuantity - quantity));

                    if (rows == 0) throw new InsufficientStockException(item.ProductName);
                }

                _db.Orders.Add(order);
                await _db.SaveChangesAsync();
                await transaction.CommitAsync();
            });

            return order!;
        }

        private async Task<string> NewOrderNumberAsync()
        {
            const string alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

            for (var attempt = 0; attempt < 10; attempt++)
            {
                var chars = new char[5];
                for (var i = 0; i < chars.Length; i++)
                    chars[i] = alphabet[RandomNumberGenerator.GetInt32(alphabet.Length)];

                var number = $"PF-{DateTime.UtcNow:yyMMdd}-{new string(chars)}";
                if (!await _db.Orders.AnyAsync(o => o.OrderNumber == number)) return number;
            }
            throw new InvalidOperationException("Could not create an order number.");
        }

        // ---------------------------------------------------------------
        // Secret link to an order (guests have no account)
        // ---------------------------------------------------------------
        public string CreateAccessToken(Order order) => _protector.Protect(order.OrderNumber);

        public async Task<Order?> GetByTokenAsync(string? token)
        {
            if (string.IsNullOrWhiteSpace(token)) return null;

            string number;
            try
            {
                number = _protector.Unprotect(token);
            }
            catch (CryptographicException)
            {
                return null;
            }

            return await _db.Orders.Include(o => o.Items)
                .FirstOrDefaultAsync(o => o.OrderNumber == number);
        }

        public Task SetPaymentReferenceAsync(int orderId, string reference)
        {
            return _db.Orders.Where(o => o.Id == orderId)
                .ExecuteUpdateAsync(s => s.SetProperty(o => o.PaymentReference, reference));
        }

        // ---------------------------------------------------------------
        // Payment confirmed (called by the webhook, or by the server-to-Stripe check)
        // Safe to call many times: it only does the work once.
        // ---------------------------------------------------------------
        public async Task<bool> MarkPaidAsync(string orderNumber, long amountMinor, string currency, string? lang)
        {
            var order = await _db.Orders.Include(o => o.Items)
                .FirstOrDefaultAsync(o => o.OrderNumber == orderNumber);

            if (order == null || order.PaymentMethod != PaymentMethod.Card)
            {
                _logger.LogWarning("Payment received for an unknown or non-card order {Number}", orderNumber);
                return false;
            }

            // The amount Stripe collected must equal the order total
            if (amountMinor != StripeGateway.ToMinor(order.Total) ||
                !string.Equals(currency, "aed", StringComparison.OrdinalIgnoreCase))
            {
                _logger.LogError("Payment amount mismatch for order {Number}: got {Amount} {Currency}, expected {Expected}",
                    orderNumber, amountMinor, currency, StripeGateway.ToMinor(order.Total));
                return false;
            }

            var updated = await _db.Orders
                .Where(o => o.Id == order.Id && o.PaymentStatus != PaymentStatus.Paid)
                .ExecuteUpdateAsync(s => s.SetProperty(o => o.PaymentStatus, PaymentStatus.Paid));

            if (updated == 0) return true;   // already handled earlier

            if (order.Status == OrderStatus.Cancelled)
            {
                // Very rare: the money arrived just as a stale order was cancelled
                _logger.LogWarning("ATTENTION: order {Number} was paid after it was cancelled. Check its stock.", orderNumber);
                await _db.Orders.Where(o => o.Id == order.Id)
                    .ExecuteUpdateAsync(s => s.SetProperty(o => o.Status, OrderStatus.Processing));
            }

            order.PaymentStatus = PaymentStatus.Paid;
            await FinalizeAsync(order, lang);
            return true;
        }

        // ---------------------------------------------------------------
        // Order is confirmed: best-seller counts, notification, confirmation email
        // ---------------------------------------------------------------
        public async Task FinalizeAsync(Order order, string? lang)
        {
            using var culture = new CultureScope(lang);

            foreach (var item in order.Items)
            {
                var variantId = item.ProductVariantId;
                var quantity = item.Quantity;
                await _db.Products
                    .Where(p => p.Variants.Any(v => v.Id == variantId))
                    .ExecuteUpdateAsync(s => s.SetProperty(p => p.SalesCount, p => p.SalesCount + quantity));
            }

            if (!string.IsNullOrEmpty(order.UserId))
            {
                _db.Notifications.Add(new Notification
                {
                    UserId = order.UserId,
                    Title = _t["Order placed"].Value,
                    Message = _t["Your order {0} was received.", order.OrderNumber].Value,
                    Link = "/Orders"
                });
                await _db.SaveChangesAsync();
            }

            var request = _http.HttpContext?.Request;
            var baseUrl = request != null ? $"{request.Scheme}://{request.Host}" : "";
            var invoiceUrl = $"{baseUrl}/Invoice?t={Uri.EscapeDataString(CreateAccessToken(order))}";

            await _email.SendAsync(
                order.Email,
                _t["Your ProFuel order {0}", order.OrderNumber].Value,
                BuildConfirmationHtml(order, invoiceUrl));
        }

        // ---------------------------------------------------------------
        // Cancel card orders that were never paid and give the stock back
        // ---------------------------------------------------------------
        public async Task CancelStaleCardOrdersAsync()
        {
            var cutoff = DateTime.UtcNow.AddMinutes(-60);

            var stale = await _db.Orders.Include(o => o.Items)
                .Where(o => o.PaymentMethod == PaymentMethod.Card &&
                            o.PaymentStatus == PaymentStatus.Pending &&
                            o.Status != OrderStatus.Cancelled &&
                            o.CreatedAt < cutoff)
                .OrderBy(o => o.CreatedAt)
                .Take(20)
                .ToListAsync();

            foreach (var order in stale)
            {
                if (!string.IsNullOrEmpty(order.PaymentReference) && _gateway.IsConfigured)
                {
                    var intent = await _gateway.GetIntentAsync(order.PaymentReference);
                    if (intent != null && intent.Status == "succeeded")
                    {
                        await MarkPaidAsync(order.OrderNumber, intent.AmountMinor, intent.Currency, intent.Lang);
                        continue;
                    }
                    await _gateway.CancelIntentAsync(order.PaymentReference);
                }

                // Flip the status first (only one request can win), then return the stock
                var flipped = await _db.Orders
                    .Where(o => o.Id == order.Id && o.Status != OrderStatus.Cancelled)
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(o => o.Status, OrderStatus.Cancelled)
                        .SetProperty(o => o.PaymentStatus, PaymentStatus.Failed));

                if (flipped == 0) continue;

                foreach (var item in order.Items)
                {
                    var variantId = item.ProductVariantId;
                    var quantity = item.Quantity;
                    await _db.ProductVariants
                        .Where(v => v.Id == variantId)
                        .ExecuteUpdateAsync(s => s.SetProperty(v => v.StockQuantity, v => v.StockQuantity + quantity));
                }
            }
        }

        // ---------------------------------------------------------------
        // Confirmation email
        // ---------------------------------------------------------------
        private string BuildConfirmationHtml(Order order, string invoiceUrl)
        {
            var rtl = Lang.IsRtl;
            var dir = rtl ? "rtl" : "ltr";
            var align = rtl ? "right" : "left";
            var opposite = rtl ? "left" : "right";
            var vatPercent = (_store.VatRate * 100m).ToString("0.##", CultureInfo.InvariantCulture);

            static string E(string? text) => WebWebUtilityEncode(text);

            var rows = new StringBuilder();
            foreach (var item in order.Items)
            {
                rows.Append(
                    $"<tr><td style='padding:8px 0;border-bottom:1px solid #E7E2D9;'>{E(item.ProductName)} · {E(item.VariantName)} × {item.Quantity}</td>" +
                    $"<td dir='ltr' style='padding:8px 0;border-bottom:1px solid #E7E2D9;text-align:{opposite};white-space:nowrap;'>{E(Money.Format(item.LineTotal))}</td></tr>");
            }

            string Row(string label, string value, bool bold = false)
            {
                var weight = bold ? "font-weight:bold;font-size:16px;" : "";
                return $"<tr><td style='padding:4px 0;{weight}'>{E(label)}</td>" +
                       $"<td dir='ltr' style='padding:4px 0;text-align:{opposite};white-space:nowrap;{weight}'>{E(value)}</td></tr>";
            }

            var totals = new StringBuilder();
            totals.Append(Row(_t["Subtotal"].Value, Money.Format(order.Subtotal)));
            if (order.DiscountAmount > 0)
                totals.Append(Row(_t["Discount"].Value, "−" + Money.Format(order.DiscountAmount)));
            totals.Append(Row(_t["Shipping"].Value, Money.Format(order.ShippingCost)));
            totals.Append(Row(_t["VAT ({0}%)", vatPercent].Value, Money.Format(order.VatAmount)));
            totals.Append(Row(_t["Total"].Value, Money.Format(order.Total), bold: true));

            var payment = order.PaymentMethod == PaymentMethod.CashOnDelivery
                ? _t["Cash on delivery"].Value + ". " + _t["Please pay {0} in cash when your order arrives.", Money.Format(order.Total)].Value
                : _t["Paid by card"].Value;

            var eta = order.EstimatedDeliveryDate?.ToString("d MMM yyyy", CultureInfo.InvariantCulture) ?? "";
            var address = $"{order.FirstName} {order.LastName}, {order.Address}"
                          + (string.IsNullOrWhiteSpace(order.Apartment) ? "" : $", {order.Apartment}")
                          + $", {order.City}, {order.Emirate}";

            return $@"<!DOCTYPE html>
<html dir='{dir}'>
<body style='margin:0;padding:0;background:#FAF7F2;font-family:Arial,Tahoma,sans-serif;color:#111111;'>
  <table width='100%' cellpadding='0' cellspacing='0' style='background:#FAF7F2;'>
    <tr><td align='center' style='padding:24px 12px;'>
      <table width='600' cellpadding='0' cellspacing='0' style='max-width:600px;width:100%;background:#ffffff;border-radius:12px;overflow:hidden;'>
        <tr><td align='center' style='background:#0D0D0D;padding:22px;font-size:30px;font-weight:bold;letter-spacing:2px;'>
          <span style='color:#ffffff;'>PRO</span><span style='color:#FF5A1F;'>FUEL</span>
        </td></tr>
        <tr><td style='padding:28px;text-align:{align};'>
          <h2 style='margin:0 0 10px 0;font-size:22px;'>{E(_t["Thank you for your order!"].Value)}</h2>
          <p style='margin:0 0 20px 0;font-size:15px;line-height:1.6;'>{E(_t["We received your order {0}. Here is a summary.", order.OrderNumber].Value)}</p>
          <table width='100%' cellpadding='0' cellspacing='0' style='font-size:14px;'>{rows}</table>
          <table width='100%' cellpadding='0' cellspacing='0' style='font-size:14px;margin-top:12px;'>{totals}</table>
          <p style='margin:20px 0 4px 0;font-size:14px;'><strong>{E(_t["Payment"].Value)}:</strong> {E(payment)}</p>
          <p style='margin:0 0 4px 0;font-size:14px;'><strong>{E(_t["Estimated delivery"].Value)}:</strong> <span dir='ltr'>{E(eta)}</span></p>
          <p style='margin:0 0 24px 0;font-size:14px;'><strong>{E(_t["Delivery address"].Value)}:</strong> {E(address)}</p>
          <p style='margin:0 0 20px 0;text-align:center;'>
            <a href='{E(invoiceUrl)}' style='display:inline-block;background:#FF5A1F;color:#0D0D0D;font-weight:bold;text-decoration:none;padding:14px 28px;border-radius:8px;'>{E(_t["View invoice"].Value)}</a>
          </p>
        </td></tr>
      </table>
    </td></tr>
  </table>
</body>
</html>";
        }

        private static string WebWebUtilityEncode(string? text) => WebUtility.HtmlEncode(text ?? "");
    }

    // Runs a block of code in a chosen language (used so emails are written in the customer's language)
    internal sealed class CultureScope : IDisposable
    {
        private readonly CultureInfo _oldCulture = CultureInfo.CurrentCulture;
        private readonly CultureInfo _oldUiCulture = CultureInfo.CurrentUICulture;

        public CultureScope(string? lang)
        {
            if (lang == "ar-AE" || lang == "en")
            {
                var culture = new CultureInfo(lang);
                CultureInfo.CurrentCulture = culture;
                CultureInfo.CurrentUICulture = culture;
            }
        }

        public void Dispose()
        {
            CultureInfo.CurrentCulture = _oldCulture;
            CultureInfo.CurrentUICulture = _oldUiCulture;
        }
    }
}