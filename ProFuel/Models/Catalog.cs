using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace ProFuel.Models
{
    public class Category
    {
        public int Id { get; set; }

        [Required, StringLength(80)]
        public string Name { get; set; } = string.Empty;

        [StringLength(80)]
        public string? NameAr { get; set; }

        [Required, StringLength(80)]
        public string Slug { get; set; } = string.Empty;

        public ICollection<Product> Products { get; set; } = new List<Product>();
    }

    public class Product
    {
        public int Id { get; set; }

        [Required, StringLength(120)]
        public string Name { get; set; } = string.Empty;

        [StringLength(120)]
        public string? NameAr { get; set; }

        [Required, StringLength(140)]
        public string Slug { get; set; } = string.Empty;

        [Required, StringLength(2000)]
        public string Description { get; set; } = string.Empty;

        [StringLength(2000)]
        public string? DescriptionAr { get; set; }

        public int CategoryId { get; set; }
        public Category? Category { get; set; }

        [StringLength(1000)]
        public string Ingredients { get; set; } = string.Empty;

        [StringLength(300)]
        public string AllergenInfo { get; set; } = string.Empty;

        [StringLength(500)]
        public string? DietaryNote { get; set; }

        public bool IsVegetarian { get; set; }
        public bool IsVegan { get; set; }
        public bool IsGlutenFree { get; set; }

        // Nutrition facts (per serving)
        public int ProteinPerServing { get; set; }
        public int Calories { get; set; }
        public int CarbsGrams { get; set; }
        public decimal FatGrams { get; set; }

        [StringLength(500)]
        public string HowToUse { get; set; } = string.Empty;

        [StringLength(500)]
        public string? HowToUseAr { get; set; }

        [StringLength(500)]
        public string BestServedIn { get; set; } = string.Empty;

        [StringLength(500)]
        public string? BestServedInAr { get; set; }

        [StringLength(500)]
        public string StorageTips { get; set; } = string.Empty;

        [StringLength(300)]
        public string? Notes { get; set; }

        public bool IsFeatured { get; set; }
        public int SalesCount { get; set; }          // used for "Best selling" sort
        public bool IsActive { get; set; } = true;
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        public ICollection<ProductImage> Images { get; set; } = new List<ProductImage>();
        public ICollection<ProductVariant> Variants { get; set; } = new List<ProductVariant>();
        public ICollection<Review> Reviews { get; set; } = new List<Review>();
    }

    public class ProductImage
    {
        public int Id { get; set; }
        public int ProductId { get; set; }
        public Product? Product { get; set; }

        [Required, StringLength(300)]
        public string ImageUrl { get; set; } = string.Empty;

        public int SortOrder { get; set; }
    }

    public class ProductVariant
    {
        public int Id { get; set; }
        public int ProductId { get; set; }
        public Product? Product { get; set; }

        [Required, StringLength(40)]
        public string Size { get; set; } = string.Empty;     // "1kg", "2kg"

        [StringLength(80)]
        public string Flavor { get; set; } = string.Empty;

        [Required, StringLength(60)]
        public string Sku { get; set; } = string.Empty;

        public decimal Price { get; set; }                   // AED, without VAT
        public int StockQuantity { get; set; }
        public bool IsActive { get; set; } = true;

        [NotMapped]
        public bool IsInStock => StockQuantity > 0;
    }
}