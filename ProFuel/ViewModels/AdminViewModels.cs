using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;
using Microsoft.AspNetCore.Mvc.Rendering;
using ProFuel.Models;

namespace ProFuel.ViewModels
{
    // Page numbers under a table
    public class PagerModel
    {
        public int Page { get; set; } = 1;
        public int TotalPages { get; set; } = 1;
        public string Path { get; set; } = string.Empty;
        public string Query { get; set; } = string.Empty;   // other filters, like "q=choc&status=Shipped"

        public string Url(int page)
        {
            var parts = new List<string>();
            if (!string.IsNullOrEmpty(Query)) parts.Add(Query);
            if (page > 1) parts.Add("page=" + page);
            return Path + (parts.Count > 0 ? "?" + string.Join("&", parts) : "");
        }
    }

    // ---------- Dashboard ----------
    public class DayPoint
    {
        public DateTime Date { get; set; }
        public decimal Total { get; set; }
    }

    public class LowStockItem
    {
        public int ProductId { get; set; }
        public string ProductName { get; set; } = string.Empty;
        public string Size { get; set; } = string.Empty;
        public string Sku { get; set; } = string.Empty;
        public int Stock { get; set; }
    }

    public class AdminDashboardViewModel
    {
        public decimal Sales30 { get; set; }
        public decimal Vat30 { get; set; }
        public int Orders30 { get; set; }
        public decimal SalesAll { get; set; }
        public int OrdersAll { get; set; }
        public int ToProcess { get; set; }
        public int Customers { get; set; }
        public int CancelledCount { get; set; }
        public int LowStockThreshold { get; set; }
        public Dictionary<OrderStatus, int> ByStatus { get; set; } = new();
        public List<DayPoint> Days { get; set; } = new();
        public List<Product> TopProducts { get; set; } = new();
        public List<LowStockItem> LowStock { get; set; } = new();
        public List<Order> Latest { get; set; } = new();
        public decimal AverageOrder => Orders30 > 0 ? Sales30 / Orders30 : 0;
    }

    // ---------- Products ----------
    public class AdminProductRow
    {
        public Product Product { get; set; } = null!;
        public int TotalStock { get; set; }
        public decimal MinPrice { get; set; }
        public decimal MaxPrice { get; set; }
        public string Image { get; set; } = "/images/placeholder.svg";
        public bool HasLowStock { get; set; }
    }

    public class AdminProductListViewModel
    {
        public List<AdminProductRow> Rows { get; set; } = new();
        public PagerModel Pager { get; set; } = new();
        public string? Search { get; set; }
        public bool LowStockOnly { get; set; }
        public int TotalCount { get; set; }
    }

    public class VariantInput
    {
        public int Id { get; set; }

        [StringLength(40)]
        public string? Size { get; set; }

        [StringLength(60)]
        public string? Sku { get; set; }

        public decimal Price { get; set; }
        public int Stock { get; set; }
        public bool IsActive { get; set; } = true;
    }

    public class ImageInput
    {
        public int Id { get; set; }
        public string Url { get; set; } = string.Empty;
        public bool Remove { get; set; }
    }

    public class ProductEditViewModel
    {
        public int Id { get; set; }

        [Required, StringLength(120)]
        [Display(Name = "Name (English)")]
        public string Name { get; set; } = string.Empty;

        [StringLength(120)]
        [Display(Name = "Name (Arabic)")]
        public string? NameAr { get; set; }

        [StringLength(140)]
        [Display(Name = "Web address (slug)")]
        public string? Slug { get; set; }

        [Display(Name = "Type")]
        public int CategoryId { get; set; }

        [Required, StringLength(2000)]
        [Display(Name = "Description (English)")]
        public string Description { get; set; } = string.Empty;

        [StringLength(2000)]
        [Display(Name = "Description (Arabic)")]
        public string? DescriptionAr { get; set; }

        [StringLength(1000)]
        public string? Ingredients { get; set; }

        [StringLength(300)]
        [Display(Name = "Allergen info")]
        public string? AllergenInfo { get; set; }

        [StringLength(500)]
        [Display(Name = "Private note (never shown to customers)")]
        public string? DietaryNote { get; set; }

        public bool IsVegetarian { get; set; }
        public bool IsVegan { get; set; }
        public bool IsGlutenFree { get; set; }

        [Range(0, 1000)] public int ProteinPerServing { get; set; }
        [Range(0, 5000)] public int Calories { get; set; }
        [Range(0, 1000)] public int CarbsGrams { get; set; }
        [Range(0, 1000)] public decimal FatGrams { get; set; }

        [StringLength(500)] public string? HowToUse { get; set; }
        [StringLength(500)] public string? HowToUseAr { get; set; }
        [StringLength(500)] public string? BestServedIn { get; set; }
        [StringLength(500)] public string? BestServedInAr { get; set; }
        [StringLength(500)] public string? StorageTips { get; set; }
        [StringLength(300)] public string? Notes { get; set; }

        public bool IsFeatured { get; set; }
        public bool IsActive { get; set; } = true;

        public List<VariantInput> Variants { get; set; } = new();
        public List<ImageInput> ExistingImages { get; set; } = new();
        public int? MainImageId { get; set; }
        public IFormFile[]? NewImages { get; set; }

        [ValidateNever]
        public List<SelectListItem> Categories { get; set; } = new();
    }

    // ---------- Orders ----------
    public class AdminOrderListViewModel
    {
        public List<Order> Orders { get; set; } = new();
        public PagerModel Pager { get; set; } = new();
        public string? Search { get; set; }
        public string? Status { get; set; }
        public string? Payment { get; set; }
        public int TotalCount { get; set; }
    }

    public class AdminOrderDetailsViewModel
    {
        public Order Order { get; set; } = null!;
        public string InvoiceUrl { get; set; } = string.Empty;
    }

    // ---------- Discount codes ----------
    public class DiscountRow
    {
        public DiscountCode Code { get; set; } = null!;
        public int Used { get; set; }
    }

    public class DiscountEditViewModel
    {
        public int Id { get; set; }

        [Required, StringLength(40, MinimumLength = 3)]
        public string Code { get; set; } = string.Empty;

        [Range(1, 100)]
        [Display(Name = "Percent off")]
        public int PercentOff { get; set; } = 10;

        public bool IsActive { get; set; } = true;

        [Display(Name = "First order only")]
        public bool FirstOrderOnly { get; set; } = true;

        [Display(Name = "One use per customer")]
        public bool OneUsePerCustomer { get; set; } = true;

        [Display(Name = "Show to customers (cart and checkout)")]
        public bool IsPublic { get; set; }

        [Display(Name = "Expires on (optional)")]
        [DataType(DataType.Date)]
        public DateTime? ExpiresAt { get; set; }
    }

    // ---------- Messages, reviews, users ----------
    public class AdminMessageListViewModel
    {
        public List<ContactMessage> Messages { get; set; } = new();
        public PagerModel Pager { get; set; } = new();
        public int UnreadCount { get; set; }
    }

    public class AdminReviewRow
    {
        public Review Review { get; set; } = null!;
        public string ProductName { get; set; } = string.Empty;
        public string ProductSlug { get; set; } = string.Empty;
        public string Reviewer { get; set; } = string.Empty;
    }

    public class AdminReviewListViewModel
    {
        public List<AdminReviewRow> Rows { get; set; } = new();
        public PagerModel Pager { get; set; } = new();
    }

    public class AdminUserRow
    {
        public ApplicationUser User { get; set; } = null!;
        public List<string> Roles { get; set; } = new();
        public int OrderCount { get; set; }
        public bool IsAdmin => Roles.Contains("Admin");
    }

    public class AdminUserListViewModel
    {
        public List<AdminUserRow> Rows { get; set; } = new();
        public PagerModel Pager { get; set; } = new();
        public string? Search { get; set; }
        public string CurrentUserId { get; set; } = string.Empty;
    }
}