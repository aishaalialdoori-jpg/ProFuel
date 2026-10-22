using Microsoft.EntityFrameworkCore;
using Org.BouncyCastle.Asn1.X9;
using ProFuel.Data;
using ProFuel.Models;
using ProFuel.ViewModels;

namespace ProFuel.Services
{
    public class DiscountResult
    {
        public bool Valid { get; set; }
        public DiscountCode? Code { get; set; }
        public string? ErrorKey { get; set; }   // English text, translated by the caller
    }

    public interface IDiscountService
    {
        Task<DiscountResult> ValidateAsync(string? code, string? userId, string? email);
        Task<List<OfferInfo>> GetPublicOffersAsync(string? userId, string? email);
    }

    public class DiscountService : IDiscountService
    {
        private readonly ApplicationDbContext _db;

        public DiscountService(ApplicationDbContext db)
        {
            _db = db;
        }

        public async Task<DiscountResult> ValidateAsync(string? code, string? userId, string? email)
        {
            if (string.IsNullOrWhiteSpace(code))
                return Fail("Enter a discount code.");

            var normalized = code.Trim().ToUpperInvariant();

            var discount = await _db.DiscountCodes.AsNoTracking()
                .FirstOrDefaultAsync(d => d.Code == normalized);

            if (discount == null || !discount.IsActive)
                return Fail("That code isn't valid.");

            if (discount.ExpiresAt.HasValue && discount.ExpiresAt.Value < DateTime.UtcNow)
                return Fail("This code has expired.");

            // We can only check a customer's history when we know who they are
            var mail = string.IsNullOrWhiteSpace(email) ? null : email.Trim();
            if (!string.IsNullOrEmpty(userId) || mail != null)
            {
                // An order counts as "used" when it is paid, or cash on delivery and not cancelled.
                // (An abandoned card payment does NOT use up the code.)
                var counted = _db.Orders.AsNoTracking()
                    .Where(o => (userId != null && o.UserId == userId) || (mail != null && o.Email == mail))
                    .Where(o => o.PaymentStatus == PaymentStatus.Paid ||
                                (o.PaymentMethod == PaymentMethod.CashOnDelivery && o.Status != OrderStatus.Cancelled));

                if (discount.FirstOrderOnly && await counted.AnyAsync())
                    return Fail("This code is valid on your first order only.");

                if (discount.OneUsePerCustomer && await counted.AnyAsync(o => o.DiscountCodeId == discount.Id))
                    return Fail("You have already used this code.");
            }

            return new DiscountResult { Valid = true, Code = discount };
        }

        // The public codes this customer could really use right now
        public async Task<List<OfferInfo>> GetPublicOffersAsync(string? userId, string? email)
        {
            var now = DateTime.UtcNow;
            var codes = await _db.DiscountCodes.AsNoTracking()
                .Where(d => d.IsPublic && d.IsActive && (d.ExpiresAt == null || d.ExpiresAt > now))
                .OrderByDescending(d => d.PercentOff)
                .ToListAsync();

            var offers = new List<OfferInfo>();
            foreach (var code in codes)
            {
                var check = await ValidateAsync(code.Code, userId, email);
                if (!check.Valid) continue;

                offers.Add(new OfferInfo
                {
                    Code = code.Code,
                    PercentOff = code.PercentOff,
                    FirstOrderOnly = code.FirstOrderOnly,
                    ExpiresAt = code.ExpiresAt
                });
            }
            return offers;
        }

        private static DiscountResult Fail(string key) => new DiscountResult { Valid = false, ErrorKey = key };
    }
}