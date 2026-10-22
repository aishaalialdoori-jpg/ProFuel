namespace ProFuel.Models
{
    public class StoreSettings
    {
        public string Name { get; set; } = "ProFuel";
        public string Currency { get; set; } = "AED";
        public decimal VatRate { get; set; } = 0.05m;
        public decimal StandardShipping { get; set; } = 20;
        public decimal WesternShipping { get; set; } = 25;
        public int WelcomeDiscountPercent { get; set; } = 15;
        public int LowStockThreshold { get; set; } = 5;
        public bool AllowGuestCheckout { get; set; } = true;

        // Delivery estimate
        public int EstimatedDeliveryDays { get; set; } = 3;
        public int WesternExtraDays { get; set; } = 2;

        // Refund policy page
        public int ReturnWindowDays { get; set; } = 7;

        // Shown on invoices, the contact page, and the policy pages
        public string CompanyName { get; set; } = "ProFuel";
        public string CompanyAddress { get; set; } = string.Empty;
        public string TaxRegistrationNumber { get; set; } = string.Empty;
        public string SupportEmail { get; set; } = string.Empty;
    }
}