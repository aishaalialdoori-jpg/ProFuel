using ProFuel.Models;

namespace ProFuel.ViewModels
{
    // Filters coming from the Catalog page address (?search=...&category=...)
    public class ProductQuery
    {
        public string? Search { get; set; }
        public List<string> Category { get; set; } = new();
        public bool InStock { get; set; }
        public bool OutOfStock { get; set; }
        public decimal? MinPrice { get; set; }
        public decimal? MaxPrice { get; set; }
        public string Sort { get; set; } = "featured";
        public int Page { get; set; } = 1;
    }

    public class ProductListViewModel
    {
        public ProductQuery Query { get; set; } = new();
        public List<Product> Products { get; set; } = new();
        public List<Category> Categories { get; set; } = new();
        public int TotalCount { get; set; }
        public int Page { get; set; } = 1;
        public int TotalPages { get; set; } = 1;
        public int PageSize { get; set; }
        public decimal HighestPrice { get; set; }
    }

    public class ProductDetailsViewModel
    {
        public Product Product { get; set; } = null!;
        public List<Product> SameCategory { get; set; } = new();   // flavor pills
        public List<Product> Related { get; set; } = new();        // "You may also like"
        public List<Review> Reviews { get; set; } = new();
        public double AverageRating { get; set; }
        public int ReviewCount { get; set; }
        public bool IsWishlisted { get; set; }
        public Review? MyReview { get; set; }
    }
}