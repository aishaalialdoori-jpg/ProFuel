using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using ProFuel.Data;
using ProFuel.Models;
using ProFuel.ViewModels;

namespace ProFuel.Services
{
    public interface ICartService
    {
        Task<CartViewModel> GetCartAsync();
        Task<int> CountAsync();
        Task<(bool Ok, string? Message)> AddAsync(int variantId, int quantity);
        Task<(bool Ok, string? Message)> SetQuantityAsync(int variantId, int quantity);
        Task RemoveAsync(int variantId);
        Task ClearAsync();
        Task MergeGuestCartAsync(string userId);
        Task<(bool Ok, string? Message)> ApplyDiscountAsync(string? code);
        void RemoveDiscount();
    }

    public class CartService : ICartService
    {
        private const string CartCookie = "pf_cart";
        private const string DiscountCookie = "pf_discount";
        private const int MaxPerLine = 20;
        private const int MaxLines = 40;

        private class GuestItem
        {
            public int VariantId { get; set; }
            public int Qty { get; set; }
        }

        private readonly ApplicationDbContext _db;
        private readonly IHttpContextAccessor _http;
        private readonly IDiscountService _discounts;
        private readonly IStringLocalizer<SharedResource> _t;

        private List<GuestItem>? _guest;          // guest cart, read once per request
        private string? _discountOverride;        // discount set during this request
        private bool _discountOverrideSet;

        public CartService(ApplicationDbContext db, IHttpContextAccessor http,
                           IDiscountService discounts, IStringLocalizer<SharedResource> t)
        {
            _db = db;
            _http = http;
            _discounts = discounts;
            _t = t;
        }

        private HttpContext Ctx => _http.HttpContext!;

        private string? UserId =>
            Ctx.User.Identity?.IsAuthenticated == true ? Ctx.User.FindFirstValue(ClaimTypes.NameIdentifier) : null;

        private string? UserEmail =>
            Ctx.User.Identity?.IsAuthenticated == true ? Ctx.User.FindFirstValue(ClaimTypes.Email) : null;

        // ---------------------------------------------------------------
        // Guest cart (cookie)
        // ---------------------------------------------------------------
        private List<GuestItem> Guest()
        {
            if (_guest != null) return _guest;

            _guest = new List<GuestItem>();
            var raw = Ctx.Request.Cookies[CartCookie];
            if (!string.IsNullOrWhiteSpace(raw))
            {
                foreach (var part in raw.Split(',', StringSplitOptions.RemoveEmptyEntries))
                {
                    var bits = part.Split(':');
                    if (bits.Length == 2 &&
                        int.TryParse(bits[0], out var id) &&
                        int.TryParse(bits[1], out var qty) &&
                        id > 0 && qty > 0 &&
                        _guest.All(g => g.VariantId != id))
                    {
                        _guest.Add(new GuestItem { VariantId = id, Qty = Math.Min(qty, MaxPerLine) });
                    }
                    if (_guest.Count >= MaxLines) break;
                }
            }
            return _guest;
        }

        private void SaveGuest()
        {
            var list = Guest();
            if (list.Count == 0)
            {
                Ctx.Response.Cookies.Delete(CartCookie);
                return;
            }

            Ctx.Response.Cookies.Append(
                CartCookie,
                string.Join(",", list.Select(g => $"{g.VariantId}:{g.Qty}")),
                new CookieOptions
                {
                    Expires = DateTimeOffset.UtcNow.AddDays(30),
                    HttpOnly = true,
                    IsEssential = true,
                    SameSite = SameSiteMode.Lax,
                    Secure = Ctx.Request.IsHttps
                });
        }

        // ---------------------------------------------------------------
        // Low-level read / write (guest cookie or saved cart)
        // ---------------------------------------------------------------
        private async Task<int> GetQuantityAsync(int variantId)
        {
            var uid = UserId;
            if (uid == null)
                return Guest().FirstOrDefault(g => g.VariantId == variantId)?.Qty ?? 0;

            return await _db.CartItems
                .Where(c => c.UserId == uid && c.ProductVariantId == variantId)
                .Select(c => c.Quantity)
                .FirstOrDefaultAsync();
        }

        private async Task SetQuantityInternalAsync(int variantId, int quantity)
        {
            var uid = UserId;
            if (uid == null)
            {
                var list = Guest();
                var item = list.FirstOrDefault(g => g.VariantId == variantId);
                if (item == null)
                {
                    if (list.Count >= MaxLines) return;
                    list.Add(new GuestItem { VariantId = variantId, Qty = quantity });
                }
                else
                {
                    item.Qty = quantity;
                }
                SaveGuest();
                return;
            }

            var row = await _db.CartItems
                .FirstOrDefaultAsync(c => c.UserId == uid && c.ProductVariantId == variantId);
            if (row == null)
                _db.CartItems.Add(new CartItem { UserId = uid, ProductVariantId = variantId, Quantity = quantity });
            else
                row.Quantity = quantity;
            await _db.SaveChangesAsync();
        }

        private async Task RemoveInternalAsync(int variantId)
        {
            var uid = UserId;
            if (uid == null)
            {
                Guest().RemoveAll(g => g.VariantId == variantId);
                SaveGuest();
                return;
            }

            var row = await _db.CartItems
                .FirstOrDefaultAsync(c => c.UserId == uid && c.ProductVariantId == variantId);
            if (row != null)
            {
                _db.CartItems.Remove(row);
                await _db.SaveChangesAsync();
            }
        }

        private Task<ProductVariant?> GetVariantAsync(int variantId)
        {
            return _db.ProductVariants
                .Include(v => v.Product)
                .FirstOrDefaultAsync(v => v.Id == variantId && v.IsActive && v.Product!.IsActive);
        }

        // ---------------------------------------------------------------
        // Public operations
        // ---------------------------------------------------------------
        public async Task<int> CountAsync()
        {
            var uid = UserId;
            if (uid == null) return Guest().Sum(g => g.Qty);

            return await _db.CartItems
                .Where(c => c.UserId == uid)
                .SumAsync(c => (int?)c.Quantity) ?? 0;
        }

        public async Task<(bool Ok, string? Message)> AddAsync(int variantId, int quantity)
        {
            quantity = Math.Clamp(quantity, 1, MaxPerLine);

            var variant = await GetVariantAsync(variantId);
            if (variant == null)
                return (false, _t["This product is no longer available."].Value);
            if (variant.StockQuantity <= 0)
                return (false, _t["Sorry, this item is sold out."].Value);

            var limit = Math.Min(variant.StockQuantity, MaxPerLine);
            var target = await GetQuantityAsync(variantId) + quantity;

            string? message = null;
            if (target > limit)
            {
                target = limit;
                message = _t["Only {0} available. We updated your cart.", limit].Value;
            }

            await SetQuantityInternalAsync(variantId, target);
            return (true, message);
        }

        public async Task<(bool Ok, string? Message)> SetQuantityAsync(int variantId, int quantity)
        {
            if (quantity <= 0)
            {
                await RemoveInternalAsync(variantId);
                return (true, null);
            }

            var variant = await GetVariantAsync(variantId);
            if (variant == null || variant.StockQuantity <= 0)
            {
                await RemoveInternalAsync(variantId);
                return (false, _t["This product is no longer available."].Value);
            }

            var limit = Math.Min(variant.StockQuantity, MaxPerLine);
            string? message = null;
            if (quantity > limit)
            {
                quantity = limit;
                message = _t["Only {0} available. We updated your cart.", limit].Value;
            }

            await SetQuantityInternalAsync(variantId, quantity);
            return (true, message);
        }

        public Task RemoveAsync(int variantId) => RemoveInternalAsync(variantId);

        public async Task ClearAsync()
        {
            var uid = UserId;
            if (uid == null)
            {
                Guest().Clear();
                SaveGuest();
            }
            else
            {
                var rows = await _db.CartItems.Where(c => c.UserId == uid).ToListAsync();
                _db.CartItems.RemoveRange(rows);
                await _db.SaveChangesAsync();
            }
            RemoveDiscount();
        }

        // Called right after a guest logs in: their cookie cart joins their saved cart
        public async Task MergeGuestCartAsync(string userId)
        {
            var guestItems = Guest().ToList();

            foreach (var g in guestItems)
            {
                var variant = await GetVariantAsync(g.VariantId);
                if (variant == null || variant.StockQuantity <= 0) continue;

                var limit = Math.Min(variant.StockQuantity, MaxPerLine);
                var existing = await _db.CartItems
                    .FirstOrDefaultAsync(c => c.UserId == userId && c.ProductVariantId == g.VariantId);

                if (existing == null)
                {
                    _db.CartItems.Add(new CartItem
                    {
                        UserId = userId,
                        ProductVariantId = g.VariantId,
                        Quantity = Math.Min(g.Qty, limit)
                    });
                }
                else
                {
                    existing.Quantity = Math.Min(existing.Quantity + g.Qty, limit);
                }
            }

            if (guestItems.Count > 0) await _db.SaveChangesAsync();
            Ctx.Response.Cookies.Delete(CartCookie);
        }

        // ---------------------------------------------------------------
        // Discount code
        // ---------------------------------------------------------------
        private string? CurrentDiscountCode() =>
            _discountOverrideSet ? _discountOverride : Ctx.Request.Cookies[DiscountCookie];

        public async Task<(bool Ok, string? Message)> ApplyDiscountAsync(string? code)
        {
            if (string.IsNullOrWhiteSpace(code))
                return (false, _t["Enter a discount code."].Value);

            var result = await _discounts.ValidateAsync(code, UserId, UserEmail);
            if (!result.Valid)
                return (false, _t[result.ErrorKey ?? "That code isn't valid."].Value);

            var normalized = result.Code!.Code;
            _discountOverride = normalized;
            _discountOverrideSet = true;

            Ctx.Response.Cookies.Append(DiscountCookie, normalized, new CookieOptions
            {
                Expires = DateTimeOffset.UtcNow.AddDays(7),
                HttpOnly = true,
                IsEssential = true,
                SameSite = SameSiteMode.Lax,
                Secure = Ctx.Request.IsHttps
            });

            // Guests: we can't check their order history until checkout asks for the email
            return UserId == null
                ? (true, _t["Discount applied. We'll verify it again at checkout."].Value)
                : (true, _t["Discount applied."].Value);
        }

        public void RemoveDiscount()
        {
            _discountOverride = null;
            _discountOverrideSet = true;
            Ctx.Response.Cookies.Delete(DiscountCookie);
        }

        // ---------------------------------------------------------------
        // Build the cart for display (prices always come from the database)
        // ---------------------------------------------------------------
        public async Task<CartViewModel> GetCartAsync()
        {
            var vm = new CartViewModel();

            List<(int VariantId, int Qty)> raw;
            var uid = UserId;
            if (uid == null)
            {
                raw = Guest().Select(g => (g.VariantId, g.Qty)).ToList();
            }
            else
            {
                var rows = await _db.CartItems.AsNoTracking()
                    .Where(c => c.UserId == uid)
                    .OrderBy(c => c.Id)
                    .Select(c => new { c.ProductVariantId, c.Quantity })
                    .ToListAsync();
                raw = rows.Select(r => (r.ProductVariantId, r.Quantity)).ToList();
            }

            var ids = raw.Select(r => r.VariantId).ToList();
            var variants = await _db.ProductVariants.AsNoTracking()
                .Include(v => v.Product).ThenInclude(p => p!.Images)
                .Where(v => ids.Contains(v.Id))
                .ToListAsync();

            var removedAny = false;
            var reducedAny = false;

            foreach (var item in raw)
            {
                var v = variants.FirstOrDefault(x => x.Id == item.VariantId);

                if (v == null || !v.IsActive || v.Product == null || !v.Product.IsActive || v.StockQuantity <= 0)
                {
                    await RemoveInternalAsync(item.VariantId);
                    removedAny = true;
                    continue;
                }

                var limit = Math.Min(v.StockQuantity, MaxPerLine);
                var qty = item.Qty;
                if (qty > limit)
                {
                    qty = limit;
                    await SetQuantityInternalAsync(item.VariantId, qty);
                    reducedAny = true;
                }

                vm.Lines.Add(new CartLineViewModel
                {
                    VariantId = v.Id,
                    ProductId = v.ProductId,
                    ProductSlug = v.Product.Slug,
                    Name = v.Product.Name,
                    NameAr = v.Product.NameAr,
                    Size = v.Size,
                    ImageUrl = v.Product.Images.OrderBy(i => i.SortOrder).FirstOrDefault()?.ImageUrl
                               ?? "/images/placeholder.svg",
                    UnitPrice = v.Price,
                    Quantity = qty,
                    MaxQuantity = limit
                });
            }

            if (removedAny)
                vm.Notice = _t["Some items were removed because they are no longer available."].Value;
            else if (reducedAny)
                vm.Notice = _t["Some quantities were reduced to match available stock."].Value;

            vm.Subtotal = vm.Lines.Sum(l => l.LineTotal);

            // Discount
            var code = CurrentDiscountCode();
            if (!string.IsNullOrWhiteSpace(code) && vm.Lines.Count > 0)
            {
                var result = await _discounts.ValidateAsync(code, UserId, UserEmail);
                if (result.Valid)
                {
                    vm.DiscountCode = result.Code!.Code;
                    vm.DiscountPercent = result.Code.PercentOff;
                    vm.DiscountAmount = Math.Round(
                        vm.Subtotal * result.Code.PercentOff / 100m, 2, MidpointRounding.AwayFromZero);
                }
                else
                {
                    RemoveDiscount();
                    vm.DiscountMessage = _t[result.ErrorKey ?? "That code isn't valid."].Value;
                    vm.DiscountError = true;
                }
            }

            if (vm.Lines.Count > 0)
            {
                vm.Offers = (await _discounts.GetPublicOffersAsync(UserId, UserEmail))
                    .Where(o => !string.Equals(o.Code, vm.DiscountCode, StringComparison.OrdinalIgnoreCase))
                    .ToList();
            }

            return vm;
        }
    }
}