using ProFuel.Models;

namespace ProFuel.ViewModels
{
    public class OrderListViewModel
    {
        public List<Order> Orders { get; set; } = new();
        public int Page { get; set; } = 1;
        public int TotalPages { get; set; } = 1;
        public int TotalCount { get; set; }
    }

    public class OrderDetailsViewModel
    {
        public Order Order { get; set; } = null!;
        public string InvoiceUrl { get; set; } = string.Empty;
        public string PayUrl { get; set; } = string.Empty;
        public bool CanPay { get; set; }        // unpaid card order that is still open
    }
}