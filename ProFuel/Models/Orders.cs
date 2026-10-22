using System.ComponentModel.DataAnnotations;

namespace ProFuel.Models
{
    public class DiscountCode
    {
        public int Id { get; set; }

        [Required, StringLength(40)]
        public string Code { get; set; } = string.Empty;

        public int PercentOff { get; set; }
        public bool IsActive { get; set; } = true;
        public bool FirstOrderOnly { get; set; } = true;
        public bool OneUsePerCustomer { get; set; } = true;
        public bool IsPublic { get; set; }
        public DateTime? ExpiresAt { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }

    public class Order
    {
        public int Id { get; set; }

        [Required, StringLength(30)]
        public string OrderNumber { get; set; } = string.Empty;

        // Null for guest checkout
        public string? UserId { get; set; }
        public ApplicationUser? User { get; set; }

        // Contact + shipping
        [Required, StringLength(200)]
        public string Email { get; set; } = string.Empty;

        [Required, StringLength(30)]
        public string Phone { get; set; } = string.Empty;

        [Required, StringLength(80)]
        public string FirstName { get; set; } = string.Empty;

        [Required, StringLength(80)]
        public string LastName { get; set; } = string.Empty;

        [Required, StringLength(300)]
        public string Address { get; set; } = string.Empty;

        [StringLength(100)]
        public string? Apartment { get; set; }

        [Required, StringLength(80)]
        public string City { get; set; } = string.Empty;

        [Required, StringLength(80)]
        public string Emirate { get; set; } = string.Empty;

        [StringLength(80)]
        public string Country { get; set; } = "United Arab Emirates";

        // Billing
        public bool BillingSameAsShipping { get; set; } = true;

        [StringLength(300)]
        public string? BillingAddress { get; set; }

        [StringLength(80)]
        public string? BillingCity { get; set; }

        [StringLength(80)]
        public string? BillingEmirate { get; set; }

        // Money (AED)
        public decimal Subtotal { get; set; }
        public decimal DiscountAmount { get; set; }
        public decimal ShippingCost { get; set; }
        public decimal VatAmount { get; set; }
        public decimal Total { get; set; }

        public int? DiscountCodeId { get; set; }
        public DiscountCode? DiscountCode { get; set; }

        // Payment
        public PaymentMethod PaymentMethod { get; set; }
        public PaymentStatus PaymentStatus { get; set; } = PaymentStatus.Pending;

        [StringLength(100)]
        public string? PaymentReference { get; set; }

        // Delivery tracking
        public OrderStatus Status { get; set; } = OrderStatus.Processing;
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime? EstimatedDeliveryDate { get; set; }

        public ICollection<OrderItem> Items { get; set; } = new List<OrderItem>();
    }

    public class OrderItem
    {
        public int Id { get; set; }

        public int OrderId { get; set; }
        public Order? Order { get; set; }

        public int ProductVariantId { get; set; }
        public ProductVariant? ProductVariant { get; set; }

        // Snapshot so old orders never change if a product is edited
        [StringLength(120)]
        public string ProductName { get; set; } = string.Empty;

        [StringLength(40)]
        public string VariantName { get; set; } = string.Empty;

        public decimal UnitPrice { get; set; }
        public int Quantity { get; set; }
        public decimal LineTotal { get; set; }
    }

    public class CartItem
    {
        public int Id { get; set; }

        [Required]
        public string UserId { get; set; } = string.Empty;
        public ApplicationUser? User { get; set; }

        public int ProductVariantId { get; set; }
        public ProductVariant? ProductVariant { get; set; }

        public int Quantity { get; set; } = 1;
        public DateTime AddedAt { get; set; } = DateTime.UtcNow;
    }
}