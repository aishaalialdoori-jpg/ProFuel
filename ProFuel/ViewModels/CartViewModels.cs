namespace ProFuel.ViewModels
{
    public class CartLineViewModel
    {
        public int VariantId { get; set; }
        public int ProductId { get; set; }
        public string ProductSlug { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string? NameAr { get; set; }
        public string Size { get; set; } = string.Empty;
        public string ImageUrl { get; set; } = "/images/placeholder.svg";
        public decimal UnitPrice { get; set; }
        public int Quantity { get; set; }
        public int MaxQuantity { get; set; }
        public decimal LineTotal => UnitPrice * Quantity;
    }

    // A public coupon the customer can pick
    public class OfferInfo
    {
        public string Code { get; set; } = string.Empty;
        public int PercentOff { get; set; }
        public bool FirstOrderOnly { get; set; }
        public DateTime? ExpiresAt { get; set; }
    }

    public class CartViewModel
    {
        public List<CartLineViewModel> Lines { get; set; } = new();

        public int Count => Lines.Sum(l => l.Quantity);
        public decimal Subtotal { get; set; }
        public decimal DiscountAmount { get; set; }
        public decimal EstimatedTotal => Math.Max(0, Subtotal - DiscountAmount);

        public string? DiscountCode { get; set; }
        public int DiscountPercent { get; set; }
        public string? DiscountMessage { get; set; }
        public bool DiscountError { get; set; }

        public List<OfferInfo> Offers { get; set; } = new();

        // Shown at the top of the drawer (stock changes, items removed...)
        public string? Notice { get; set; }
    }
}