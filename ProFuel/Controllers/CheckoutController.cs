using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using ProFuel.Models;
using ProFuel.Services;
using ProFuel.ViewModels;

namespace ProFuel.Controllers
{
    public class CheckoutController : Controller
    {
        private readonly ICartService _cart;
        private readonly IOrderService _orders;
        private readonly IPaymentGateway _gateway;
        private readonly IDiscountService _discounts;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly StoreSettings _store;
        private readonly IStringLocalizer<SharedResource> _t;
        private readonly IWebHostEnvironment _env;

        public CheckoutController(ICartService cart, IOrderService orders, IPaymentGateway gateway,
            IDiscountService discounts, UserManager<ApplicationUser> userManager,
            IOptions<StoreSettings> store, IStringLocalizer<SharedResource> t, IWebHostEnvironment env)
        {
            _cart = cart;
            _orders = orders;
            _gateway = gateway;
            _discounts = discounts;
            _userManager = userManager;
            _store = store.Value;
            _t = t;
            _env = env;
        }

        private bool IsLoggedIn => User.Identity?.IsAuthenticated == true;
        private string CurrentLang => Lang.IsArabic ? "ar-AE" : "en";

        // ---------------------------------------------------------------
        // Step 1: details
        // ---------------------------------------------------------------
        [HttpGet("Checkout")]
        public async Task<IActionResult> Index()
        {
            if (!_store.AllowGuestCheckout && !IsLoggedIn)
                return RedirectToAction("Login", "Account", new { returnUrl = "/Checkout" });

            var cart = await _cart.GetCartAsync();
            if (cart.Lines.Count == 0) return Redirect("~/");

            var form = new CheckoutForm { PaymentMethod = _gateway.IsConfigured ? "Card" : "Cod" };

            if (IsLoggedIn)
            {
                var user = await _userManager.GetUserAsync(User);
                if (user != null)
                {
                    form.Email = user.Email ?? "";
                    form.Phone = user.PhoneNumber ?? "";
                    form.FirstName = user.SavedFirstName ?? FirstWord(user.FullName);
                    form.LastName = user.SavedLastName ?? "";
                    form.Address = user.SavedAddress ?? "";
                    form.Apartment = user.SavedApartment;
                    form.City = user.SavedCity ?? "";
                    form.Emirate = user.SavedEmirate ?? "";
                    form.SaveInfo = !string.IsNullOrEmpty(user.SavedAddress);
                }
            }

            return View(BuildPage(form, cart));
        }

        [HttpPost("Checkout"), ValidateAntiForgeryToken]
        public async Task<IActionResult> Index([Bind(Prefix = "Form")] CheckoutForm form)
        {
            if (!_store.AllowGuestCheckout && !IsLoggedIn)
                return RedirectToAction("Login", "Account", new { returnUrl = "/Checkout" });

            // Free the stock of old unpaid card orders (cheap, runs only now and then)
            await _orders.CancelStaleCardOrdersAsync();

            var cart = await _cart.GetCartAsync();
            if (cart.Lines.Count == 0) return Redirect("~/");

            // ----- extra checks the attributes cannot do -----
            if (ShippingRegions.Find(form.Emirate) == null)
                ModelState.AddModelError("Form.Emirate", _t["Please choose a valid emirate."].Value);

            if (form.BillingOption == "different")
            {
                if (string.IsNullOrWhiteSpace(form.BillingAddress))
                    ModelState.AddModelError("Form.BillingAddress", _t["Please enter your billing address."].Value);
                if (string.IsNullOrWhiteSpace(form.BillingCity))
                    ModelState.AddModelError("Form.BillingCity", _t["Please enter your billing address."].Value);
                if (ShippingRegions.Find(form.BillingEmirate) == null)
                    ModelState.AddModelError("Form.BillingEmirate", _t["Please choose a valid emirate."].Value);
            }

            if (form.PaymentMethod != "Card" && form.PaymentMethod != "Cod")
                form.PaymentMethod = "Cod";

            if (form.PaymentMethod == "Card" && !_gateway.IsConfigured)
                ModelState.AddModelError("Form.PaymentMethod", _t["Card payments are not available right now."].Value);

            if (!ModelState.IsValid)
                return View(BuildPage(form, cart));

            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);

            // ----- discount code: check again now that we know the real email -----
            DiscountCode? discount = null;
            if (!string.IsNullOrEmpty(cart.DiscountCode))
            {
                var check = await _discounts.ValidateAsync(cart.DiscountCode, userId, form.Email);
                if (!check.Valid)
                {
                    _cart.RemoveDiscount();
                    cart = await _cart.GetCartAsync();
                    var reason = _t[check.ErrorKey ?? "That code isn't valid."].Value;
                    return View(BuildPage(form, cart, _t["Your discount code was removed: {0}", reason].Value));
                }
                discount = check.Code;
            }

            // ----- create the order (this also takes the stock) -----
            Order order;
            try
            {
                order = await _orders.CreateOrderAsync(form, cart, userId, discount);
            }
            catch (InsufficientStockException ex)
            {
                var freshCart = await _cart.GetCartAsync();   // fixes quantities and removes sold-out items
                if (freshCart.Lines.Count == 0) return Redirect("~/");
                return View(BuildPage(form, freshCart,
                    _t["Sorry, {0} no longer has enough stock. Please review your cart.", ex.ProductName].Value));
            }

            // ----- "Save this information for next time" -----
            if (userId != null && form.SaveInfo)
            {
                var user = await _userManager.GetUserAsync(User);
                if (user != null)
                {
                    user.SavedFirstName = form.FirstName.Trim();
                    user.SavedLastName = form.LastName.Trim();
                    user.SavedAddress = form.Address.Trim();
                    user.SavedApartment = string.IsNullOrWhiteSpace(form.Apartment) ? null : form.Apartment.Trim();
                    user.SavedCity = form.City.Trim();
                    user.SavedEmirate = form.Emirate;
                    if (string.IsNullOrWhiteSpace(user.PhoneNumber)) user.PhoneNumber = form.Phone.Trim();
                    await _userManager.UpdateAsync(user);
                }
            }

            var token = _orders.CreateAccessToken(order);

            if (order.PaymentMethod == PaymentMethod.CashOnDelivery)
            {
                await _orders.FinalizeAsync(order, CurrentLang);
                await _cart.ClearAsync();
                return RedirectToAction(nameof(Complete), new { t = token });
            }

            return RedirectToAction(nameof(Pay), new { t = token });
        }

        // ---------------------------------------------------------------
        // Step 2 (card): payment page with Stripe's card fields
        // ---------------------------------------------------------------
        [HttpGet("Checkout/Pay")]
        public async Task<IActionResult> Pay(string? t)
        {
            var order = await _orders.GetByTokenAsync(t);
            if (order == null) return NotFound();

            if (order.PaymentMethod != PaymentMethod.Card ||
                order.PaymentStatus == PaymentStatus.Paid ||
                order.Status == OrderStatus.Cancelled ||
                !_gateway.IsConfigured)
            {
                return RedirectToAction(nameof(Complete), new { t });
            }

            try
            {
                PaymentIntentInfo? intent = null;
                if (!string.IsNullOrEmpty(order.PaymentReference))
                    intent = await _gateway.GetIntentAsync(order.PaymentReference);

                if (intent == null)
                {
                    intent = await _gateway.CreateIntentAsync(order, CurrentLang);
                    await _orders.SetPaymentReferenceAsync(order.Id, intent.Id);
                }

                if (intent.Status == "succeeded")
                    return RedirectToAction(nameof(Complete), new { t });

                return View(new PayViewModel
                {
                    Order = order,
                    PublishableKey = _gateway.PublishableKey,
                    ClientSecret = intent.ClientSecret,
                    ReturnUrl = Url.Action(nameof(Complete), "Checkout", new { t }, Request.Scheme)!
                });
            }
            catch (Exception ex)
            {
                var message = _t["Payment is not available right now. Please try again in a few minutes."].Value;

                // On your own computer the real reason from Stripe is shown in brackets (never on the live site)
                if (_env.IsDevelopment()) message += " (" + ex.Message + ")";

                return View(new PayViewModel { Order = order, Error = message });
            }
        }

        // ---------------------------------------------------------------
        // Result page (also where Stripe sends the customer back)
        // ---------------------------------------------------------------
        [HttpGet("Checkout/Complete")]
        public async Task<IActionResult> Complete(string? t, string? redirect_status)
        {
            var order = await _orders.GetByTokenAsync(t);
            if (order == null) return NotFound();

            var vm = new CompleteViewModel
            {
                Order = order,
                Token = t!,
                InvoiceUrl = Url.Content("~/Invoice") + "?t=" + Uri.EscapeDataString(t!)
            };

            var unpaidCard = order.PaymentMethod == PaymentMethod.Card && order.PaymentStatus != PaymentStatus.Paid;
            if (unpaidCard)
            {
                if (order.Status == OrderStatus.Cancelled || redirect_status == "failed")
                    vm.Failed = true;
                else
                    vm.Confirming = true;     // the page waits for the webhook
            }
            else
            {
                await _cart.ClearAsync();     // paid, or cash on delivery
            }

            return View(vm);
        }

        // The "Confirming your payment" page asks this every 2 seconds
        [HttpGet("Checkout/Status")]
        public async Task<IActionResult> Status(string? t)
        {
            var order = await _orders.GetByTokenAsync(t);
            if (order == null) return NotFound();

            if (order.PaymentMethod == PaymentMethod.Card &&
                order.PaymentStatus != PaymentStatus.Paid &&
                order.Status != OrderStatus.Cancelled &&
                !string.IsNullOrEmpty(order.PaymentReference) &&
                _gateway.IsConfigured)
            {
                // Backup for when the webhook is slow: ask Stripe directly (server to server).
                // We never trust anything the browser sends.
                var intent = await _gateway.GetIntentAsync(order.PaymentReference);
                if (intent != null && intent.Status == "succeeded")
                {
                    await _orders.MarkPaidAsync(order.OrderNumber, intent.AmountMinor, intent.Currency, CurrentLang);
                    order = await _orders.GetByTokenAsync(t) ?? order;
                }
            }

            var status = order.PaymentStatus == PaymentStatus.Paid ? "paid"
                       : order.Status == OrderStatus.Cancelled ? "failed"
                       : "pending";
            return Json(new { status });
        }

        // ---------------------------------------------------------------
        // Helpers
        // ---------------------------------------------------------------
        private CheckoutPageViewModel BuildPage(CheckoutForm form, CartViewModel cart, string? error = null)
        {
            var region = ShippingRegions.Find(form.Emirate);
            return new CheckoutPageViewModel
            {
                Form = form,
                Cart = cart,
                Totals = _orders.CalculateTotals(cart, region),
                IsLoggedIn = IsLoggedIn,
                CardAvailable = _gateway.IsConfigured,
                Error = error
            };
        }

        private static string FirstWord(string? text) =>
            (text ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";
    }
}