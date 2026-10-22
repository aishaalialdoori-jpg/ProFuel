using System.ComponentModel.DataAnnotations;
using ProFuel.Models;

namespace ProFuel.ViewModels
{
    // What the customer types on the checkout page
    public class CheckoutForm
    {
        [Required, EmailAddress, StringLength(200)]
        [Display(Name = "Email")]
        public string Email { get; set; } = string.Empty;

        [Required, Phone, StringLength(30)]
        [Display(Name = "Phone")]
        public string Phone { get; set; } = string.Empty;

        [Required, StringLength(80)]
        [Display(Name = "First name")]
        public string FirstName { get; set; } = string.Empty;

        [Required, StringLength(80)]
        [Display(Name = "Last name")]
        public string LastName { get; set; } = string.Empty;

        [Required, StringLength(300)]
        [Display(Name = "Address")]
        public string Address { get; set; } = string.Empty;

        [StringLength(100)]
        [Display(Name = "Apartment, suite, etc. (optional)")]
        public string? Apartment { get; set; }

        [Required, StringLength(80)]
        [Display(Name = "City")]
        public string City { get; set; } = string.Empty;

        [Required]
        [Display(Name = "Emirate")]
        public string Emirate { get; set; } = string.Empty;       // region key, e.g. "dubai"

        public bool SaveInfo { get; set; }

        // "same" or "different"
        public string BillingOption { get; set; } = "same";

        [StringLength(300)]
        [Display(Name = "Billing address")]
        public string? BillingAddress { get; set; }

        [StringLength(80)]
        [Display(Name = "Billing city")]
        public string? BillingCity { get; set; }

        [Display(Name = "Billing emirate")]
        public string? BillingEmirate { get; set; }

        // "Card" or "Cod"
        [Required]
        public string PaymentMethod { get; set; } = "Card";
    }

    public class CheckoutTotals
    {
        public decimal Subtotal { get; set; }
        public decimal Discount { get; set; }
        public decimal Shipping { get; set; }
        public decimal Taxable { get; set; }
        public decimal Vat { get; set; }
        public decimal Total { get; set; }
    }

    public class CheckoutPageViewModel
    {
        public CheckoutForm Form { get; set; } = new();
        public CartViewModel Cart { get; set; } = new();
        public CheckoutTotals Totals { get; set; } = new();
        public bool IsLoggedIn { get; set; }
        public bool CardAvailable { get; set; }
        public string? Error { get; set; }
    }

    public class PayViewModel
    {
        public Order Order { get; set; } = null!;
        public string PublishableKey { get; set; } = string.Empty;
        public string ClientSecret { get; set; } = string.Empty;
        public string ReturnUrl { get; set; } = string.Empty;
        public string? Error { get; set; }
    }

    public class CompleteViewModel
    {
        public Order Order { get; set; } = null!;
        public string Token { get; set; } = string.Empty;
        public bool Confirming { get; set; }     // card paid at Stripe, waiting for confirmation
        public bool Failed { get; set; }
        public string InvoiceUrl { get; set; } = string.Empty;
    }
}