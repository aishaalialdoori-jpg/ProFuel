using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using ProFuel.Models;

namespace ProFuel.Data
{
    public class ApplicationDbContext : IdentityDbContext<ApplicationUser>
    {
        public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
            : base(options)
        {
        }

        public DbSet<Category> Categories => Set<Category>();
        public DbSet<Product> Products => Set<Product>();
        public DbSet<ProductImage> ProductImages => Set<ProductImage>();
        public DbSet<ProductVariant> ProductVariants => Set<ProductVariant>();
        public DbSet<Order> Orders => Set<Order>();
        public DbSet<OrderItem> OrderItems => Set<OrderItem>();
        public DbSet<DiscountCode> DiscountCodes => Set<DiscountCode>();
        public DbSet<CartItem> CartItems => Set<CartItem>();
        public DbSet<Notification> Notifications => Set<Notification>();
        public DbSet<ContactMessage> ContactMessages => Set<ContactMessage>();
        public DbSet<Review> Reviews => Set<Review>();
        public DbSet<WishlistItem> WishlistItems => Set<WishlistItem>();
        public DbSet<NewsletterSubscriber> NewsletterSubscribers => Set<NewsletterSubscriber>();

        protected override void OnModelCreating(ModelBuilder builder)
        {
            base.OnModelCreating(builder);

            // All money/decimal columns: 18 digits, 2 decimals
            foreach (var property in builder.Model.GetEntityTypes()
                         .SelectMany(t => t.GetProperties())
                         .Where(p => p.ClrType == typeof(decimal) || p.ClrType == typeof(decimal?)))
            {
                property.SetPrecision(18);
                property.SetScale(2);
            }

            // Unique values
            builder.Entity<Product>().HasIndex(p => p.Slug).IsUnique();
            builder.Entity<Category>().HasIndex(c => c.Slug).IsUnique();
            builder.Entity<ProductVariant>().HasIndex(v => v.Sku).IsUnique();
            builder.Entity<DiscountCode>().HasIndex(d => d.Code).IsUnique();
            builder.Entity<Order>().HasIndex(o => o.OrderNumber).IsUnique();
            builder.Entity<WishlistItem>().HasIndex(w => new { w.UserId, w.ProductId }).IsUnique();
            builder.Entity<CartItem>().HasIndex(c => new { c.UserId, c.ProductVariantId }).IsUnique();
            builder.Entity<NewsletterSubscriber>().HasIndex(n => n.Email).IsUnique();

            // Deleting a user keeps their orders (guest-style), just removes the link
            builder.Entity<Order>()
                .HasOne(o => o.User)
                .WithMany()
                .HasForeignKey(o => o.UserId)
                .OnDelete(DeleteBehavior.SetNull);

            // A variant that was ever ordered cannot be deleted
            builder.Entity<OrderItem>()
                .HasOne(i => i.ProductVariant)
                .WithMany()
                .HasForeignKey(i => i.ProductVariantId)
                .OnDelete(DeleteBehavior.Restrict);

            // A discount code used on an order cannot be deleted
            builder.Entity<Order>()
                .HasOne(o => o.DiscountCode)
                .WithMany()
                .HasForeignKey(o => o.DiscountCodeId)
                .OnDelete(DeleteBehavior.Restrict);

            // Avoid SQL Server "multiple cascade paths" errors
            builder.Entity<CartItem>()
                .HasOne(c => c.ProductVariant)
                .WithMany()
                .HasForeignKey(c => c.ProductVariantId)
                .OnDelete(DeleteBehavior.Restrict);

            builder.Entity<Review>()
                .HasOne(r => r.User)
                .WithMany()
                .HasForeignKey(r => r.UserId)
                .OnDelete(DeleteBehavior.Restrict);

            builder.Entity<WishlistItem>()
                .HasOne(w => w.Product)
                .WithMany()
                .HasForeignKey(w => w.ProductId)
                .OnDelete(DeleteBehavior.Restrict);
        }
    }
}