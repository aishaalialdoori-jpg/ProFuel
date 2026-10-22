using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ProFuel.Data;
using ProFuel.Models;
using ProFuel.Services;
using ProFuel.ViewModels;

namespace ProFuel.Controllers
{
    public class AdminProductsController : AdminBaseController
    {
        private const int PageSize = 15;
        private const long MaxImageBytes = 5 * 1024 * 1024;
        private const int MaxNewImages = 6;
        private const string Placeholder = "/images/placeholder.svg";

        private readonly ApplicationDbContext _db;
        private readonly IWebHostEnvironment _env;
        private readonly INotificationService _notifications;
        private readonly StoreSettings _store;

        public AdminProductsController(ApplicationDbContext db, IWebHostEnvironment env,
            INotificationService notifications, IOptions<StoreSettings> store)
        {
            _db = db;
            _env = env;
            _notifications = notifications;
            _store = store.Value;
        }

        // ---------------------------------------------------------------
        // List
        // ---------------------------------------------------------------
        [HttpGet("Admin/Products")]
        public async Task<IActionResult> Index(string? q, bool lowStock = false, int page = 1)
        {
            var query = _db.Products.AsNoTracking().AsQueryable();

            if (!string.IsNullOrWhiteSpace(q))
            {
                var term = q.Trim();
                query = query.Where(p => p.Name.Contains(term) || p.Slug.Contains(term) ||
                                         (p.NameAr != null && p.NameAr.Contains(term)));
            }

            var threshold = _store.LowStockThreshold;
            if (lowStock)
                query = query.Where(p => p.Variants.Any(v => v.IsActive && v.StockQuantity <= threshold));

            var total = await query.CountAsync();
            var totalPages = Math.Max(1, (int)Math.Ceiling(total / (double)PageSize));
            page = Math.Clamp(page, 1, totalPages);

            var products = await query
                .Include(p => p.Category).Include(p => p.Variants).Include(p => p.Images)
                .OrderBy(p => p.Name)
                .Skip((page - 1) * PageSize).Take(PageSize)
                .AsSplitQuery()
                .ToListAsync();

            var rows = products.Select(p =>
            {
                var active = p.Variants.Where(v => v.IsActive).ToList();
                return new AdminProductRow
                {
                    Product = p,
                    TotalStock = active.Sum(v => v.StockQuantity),
                    MinPrice = active.Count > 0 ? active.Min(v => v.Price) : 0,
                    MaxPrice = active.Count > 0 ? active.Max(v => v.Price) : 0,
                    Image = p.Images.OrderBy(i => i.SortOrder).FirstOrDefault()?.ImageUrl ?? Placeholder,
                    HasLowStock = active.Any(v => v.StockQuantity <= threshold)
                };
            }).ToList();

            var queryParts = new List<string>();
            if (!string.IsNullOrWhiteSpace(q)) queryParts.Add("q=" + Uri.EscapeDataString(q.Trim()));
            if (lowStock) queryParts.Add("lowStock=true");

            return View(new AdminProductListViewModel
            {
                Rows = rows,
                Search = q,
                LowStockOnly = lowStock,
                TotalCount = total,
                Pager = new PagerModel
                {
                    Page = page,
                    TotalPages = totalPages,
                    Path = "/Admin/Products",
                    Query = string.Join("&", queryParts)
                }
            });
        }

        // ---------------------------------------------------------------
        // Create / edit form
        // ---------------------------------------------------------------
        [HttpGet("Admin/Products/Create")]
        public async Task<IActionResult> Create()
        {
            var vm = new ProductEditViewModel
            {
                IsActive = true,
                ProteinPerServing = 25,
                Variants = new List<VariantInput>
                {
                    new() { Size = "1kg" },
                    new() { Size = "2kg" }
                }
            };
            await FillCategoriesAsync(vm);
            return View("Edit", vm);
        }

        [HttpGet("Admin/Products/Edit/{id:int}")]
        public async Task<IActionResult> Edit(int id)
        {
            var product = await _db.Products.AsNoTracking()
                .Include(p => p.Variants).Include(p => p.Images)
                .AsSplitQuery()
                .FirstOrDefaultAsync(p => p.Id == id);
            if (product == null) return NotFound();

            var vm = ToViewModel(product);
            // two empty rows so a new size can be added
            vm.Variants.Add(new VariantInput());
            vm.Variants.Add(new VariantInput());
            await FillCategoriesAsync(vm);
            return View(vm);
        }

        // ---------------------------------------------------------------
        // Save (create and edit)
        // ---------------------------------------------------------------
        [HttpPost("Admin/Products/Save"), ValidateAntiForgeryToken]
        [RequestSizeLimit(40_000_000)]
        public async Task<IActionResult> Save(ProductEditViewModel vm)
        {
            Product? product = null;
            if (vm.Id > 0)
            {
                product = await _db.Products
                    .Include(p => p.Variants).Include(p => p.Images)
                    .AsSplitQuery()
                    .FirstOrDefaultAsync(p => p.Id == vm.Id);
                if (product == null) return NotFound();
            }

            // ----- slug -----
            vm.Slug = string.IsNullOrWhiteSpace(vm.Slug) ? Slugify(vm.Name) : vm.Slug.Trim().ToLowerInvariant();
            if (!Regex.IsMatch(vm.Slug, "^[a-z0-9]+(-[a-z0-9]+)*$"))
                ModelState.AddModelError(nameof(vm.Slug), "Use only lowercase English letters, numbers and dashes.");
            else if (await _db.Products.AnyAsync(p => p.Slug == vm.Slug && p.Id != vm.Id))
                ModelState.AddModelError(nameof(vm.Slug), "Another product already uses this web address.");

            // ----- type -----
            if (!await _db.Categories.AnyAsync(c => c.Id == vm.CategoryId))
                ModelState.AddModelError(nameof(vm.CategoryId), "Choose a type.");

            // ----- sizes -----
            var rows = new List<VariantInput>();
            var seenSkus = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < vm.Variants.Count; i++)
            {
                var v = vm.Variants[i];
                var blank = v.Id == 0 && string.IsNullOrWhiteSpace(v.Size) && string.IsNullOrWhiteSpace(v.Sku)
                            && v.Price <= 0 && v.Stock == 0;
                if (blank) continue;

                if (string.IsNullOrWhiteSpace(v.Size))
                    ModelState.AddModelError($"Variants[{i}].Size", "Enter a size, like 1kg.");
                if (string.IsNullOrWhiteSpace(v.Sku))
                    ModelState.AddModelError($"Variants[{i}].Sku", "Enter a SKU code.");
                else if (!seenSkus.Add(v.Sku.Trim()))
                    ModelState.AddModelError($"Variants[{i}].Sku", "This SKU is used twice on this page.");
                else if (await _db.ProductVariants.AnyAsync(x => x.Sku == v.Sku.Trim() && x.Id != v.Id))
                    ModelState.AddModelError($"Variants[{i}].Sku", "Another size already uses this SKU.");
                if (v.Price <= 0)
                    ModelState.AddModelError($"Variants[{i}].Price", "Enter a price above 0.");
                if (v.Stock < 0)
                    ModelState.AddModelError($"Variants[{i}].Stock", "Stock can't be negative.");
                if (v.Id != 0 && (product == null || product.Variants.All(x => x.Id != v.Id)))
                    ModelState.AddModelError($"Variants[{i}].Size", "This size row no longer exists. Reload the page.");

                rows.Add(v);
            }
            if (rows.Count == 0)
                ModelState.AddModelError(string.Empty, "Add at least one size with a price.");

            // ----- new images (checked now, saved later) -----
            var files = (vm.NewImages ?? Array.Empty<Microsoft.AspNetCore.Http.IFormFile>())
                .Where(f => f.Length > 0).ToList();
            if (files.Count > MaxNewImages)
                ModelState.AddModelError(nameof(vm.NewImages), $"Upload at most {MaxNewImages} images at a time.");
            var fileTypes = new List<(Microsoft.AspNetCore.Http.IFormFile File, string Ext)>();
            foreach (var file in files.Take(MaxNewImages))
            {
                if (file.Length > MaxImageBytes)
                {
                    ModelState.AddModelError(nameof(vm.NewImages), $"“{file.FileName}” is bigger than 5 MB.");
                    continue;
                }
                var ext = await DetectImageTypeAsync(file);
                if (ext == null)
                    ModelState.AddModelError(nameof(vm.NewImages), $"“{file.FileName}” is not a JPG, PNG or WebP image.");
                else
                    fileTypes.Add((file, ext));
            }

            if (!ModelState.IsValid)
            {
                await ReloadForFormAsync(vm);
                return View("Edit", vm);
            }

            // ----- was the product completely out of stock before this save? -----
            var wasOut = product != null && product.IsActive &&
                         product.Variants.Where(v => v.IsActive).Sum(v => v.StockQuantity) == 0;

            if (product == null)
            {
                product = new Product { CreatedAt = DateTime.UtcNow };
                _db.Products.Add(product);
            }

            // ----- fields -----
            product.Name = vm.Name.Trim();
            product.NameAr = Clean(vm.NameAr);
            product.Slug = vm.Slug!;
            product.CategoryId = vm.CategoryId;
            product.Description = vm.Description.Trim();
            product.DescriptionAr = Clean(vm.DescriptionAr);
            product.Ingredients = Clean(vm.Ingredients) ?? "";
            product.AllergenInfo = Clean(vm.AllergenInfo) ?? "";
            product.DietaryNote = Clean(vm.DietaryNote);
            product.IsVegetarian = vm.IsVegetarian;
            product.IsVegan = vm.IsVegan;
            product.IsGlutenFree = vm.IsGlutenFree;
            product.ProteinPerServing = vm.ProteinPerServing;
            product.Calories = vm.Calories;
            product.CarbsGrams = vm.CarbsGrams;
            product.FatGrams = vm.FatGrams;
            product.HowToUse = Clean(vm.HowToUse) ?? "";
            product.HowToUseAr = Clean(vm.HowToUseAr);
            product.BestServedIn = Clean(vm.BestServedIn) ?? "";
            product.BestServedInAr = Clean(vm.BestServedInAr);
            product.StorageTips = Clean(vm.StorageTips) ?? "";
            product.Notes = Clean(vm.Notes);
            product.IsFeatured = vm.IsFeatured;
            product.IsActive = vm.IsActive;

            // ----- sizes -----
            foreach (var row in rows)
            {
                var variant = row.Id == 0 ? null : product.Variants.First(x => x.Id == row.Id);
                if (variant == null)
                {
                    variant = new ProductVariant();
                    product.Variants.Add(variant);
                }
                variant.Size = row.Size!.Trim();
                variant.Sku = row.Sku!.Trim();
                variant.Flavor = product.Name;
                variant.Price = Math.Round(row.Price, 2);
                variant.StockQuantity = row.Stock;
                variant.IsActive = row.IsActive;
            }
            // keep the flavor name on every size in sync with the product name
            foreach (var variant in product.Variants) variant.Flavor = product.Name;

            // ----- images -----
            var filesToDelete = new List<string>();

            foreach (var input in vm.ExistingImages.Where(i => i.Remove))
            {
                var image = product.Images.FirstOrDefault(i => i.Id == input.Id);   // always use the database value
                if (image == null) continue;
                filesToDelete.Add(image.ImageUrl);
                _db.ProductImages.Remove(image);
                product.Images.Remove(image);
            }

            foreach (var item in fileTypes)
            {
                var url = await StoreImageAsync(item.File, item.Ext);
                product.Images.Add(new ProductImage { ImageUrl = url, SortOrder = int.MaxValue });
            }

            // the black placeholder goes away once a real photo exists
            if (product.Images.Any(i => i.ImageUrl != Placeholder))
            {
                foreach (var ph in product.Images.Where(i => i.ImageUrl == Placeholder).ToList())
                {
                    if (ph.Id != 0) _db.ProductImages.Remove(ph);
                    product.Images.Remove(ph);
                }
            }
            else if (product.Images.Count == 0)
            {
                product.Images.Add(new ProductImage { ImageUrl = Placeholder, SortOrder = 0 });
            }

            // main image first, then the old order, then new uploads
            var ordered = product.Images
                .OrderBy(i => i.Id != 0 && i.Id == vm.MainImageId ? 0 : 1)
                .ThenBy(i => i.SortOrder)
                .ToList();
            for (var i = 0; i < ordered.Count; i++) ordered[i].SortOrder = i;

            await _db.SaveChangesAsync();

            foreach (var url in filesToDelete) DeleteUploadedFile(url);

            // ----- back in stock? tell the people who wishlisted it -----
            var nowIn = product.IsActive && product.Variants.Where(v => v.IsActive).Sum(v => v.StockQuantity) > 0;
            if (wasOut && nowIn)
            {
                await _notifications.NotifyBackInStockAsync(product.Id);
                TempData["AdminSuccess"] = "Product saved. Customers who wishlisted it were told it is back in stock.";
            }
            else
            {
                TempData["AdminSuccess"] = "Product saved.";
            }

            return Redirect($"/Admin/Products/Edit/{product.Id}");
        }

        // ---------------------------------------------------------------
        // Show / hide in the shop
        // ---------------------------------------------------------------
        [HttpPost("Admin/Products/ToggleActive/{id:int}"), ValidateAntiForgeryToken]
        public async Task<IActionResult> ToggleActive(int id)
        {
            var product = await _db.Products.Include(p => p.Variants).FirstOrDefaultAsync(p => p.Id == id);
            if (product == null) return NotFound();

            var wasOut = product.IsActive && product.Variants.Where(v => v.IsActive).Sum(v => v.StockQuantity) == 0;
            product.IsActive = !product.IsActive;
            await _db.SaveChangesAsync();

            TempData["AdminSuccess"] = product.IsActive
                ? $"“{product.Name}” is now visible in the shop."
                : $"“{product.Name}” is now hidden from the shop.";
            return Redirect("/Admin/Products");
        }

        // ---------------------------------------------------------------
        // Delete
        // ---------------------------------------------------------------
        [HttpPost("Admin/Products/Delete/{id:int}"), ValidateAntiForgeryToken]
        public async Task<IActionResult> Delete(int id)
        {
            var product = await _db.Products
                .Include(p => p.Variants).Include(p => p.Images)
                .AsSplitQuery()
                .FirstOrDefaultAsync(p => p.Id == id);
            if (product == null) return NotFound();

            var variantIds = product.Variants.Select(v => v.Id).ToList();

            // Past orders must keep their products, so those are hidden instead of deleted
            if (await _db.OrderItems.AnyAsync(i => variantIds.Contains(i.ProductVariantId)))
            {
                product.IsActive = false;
                await _db.SaveChangesAsync();
                TempData["AdminWarning"] =
                    $"“{product.Name}” appears in past orders, so it can't be deleted. It was hidden from the shop instead.";
                return Redirect("/Admin/Products");
            }

            var imageUrls = product.Images.Select(i => i.ImageUrl).ToList();

            await _db.CartItems.Where(c => variantIds.Contains(c.ProductVariantId)).ExecuteDeleteAsync();
            await _db.WishlistItems.Where(w => w.ProductId == id).ExecuteDeleteAsync();
            await _db.Reviews.Where(r => r.ProductId == id).ExecuteDeleteAsync();

            _db.Products.Remove(product);
            await _db.SaveChangesAsync();

            foreach (var url in imageUrls) DeleteUploadedFile(url);

            TempData["AdminSuccess"] = $"“{product.Name}” was deleted.";
            return Redirect("/Admin/Products");
        }

        // ---------------------------------------------------------------
        // Helpers
        // ---------------------------------------------------------------
        private static ProductEditViewModel ToViewModel(Product p) => new()
        {
            Id = p.Id,
            Name = p.Name,
            NameAr = p.NameAr,
            Slug = p.Slug,
            CategoryId = p.CategoryId,
            Description = p.Description,
            DescriptionAr = p.DescriptionAr,
            Ingredients = p.Ingredients,
            AllergenInfo = p.AllergenInfo,
            DietaryNote = p.DietaryNote,
            IsVegetarian = p.IsVegetarian,
            IsVegan = p.IsVegan,
            IsGlutenFree = p.IsGlutenFree,
            ProteinPerServing = p.ProteinPerServing,
            Calories = p.Calories,
            CarbsGrams = p.CarbsGrams,
            FatGrams = p.FatGrams,
            HowToUse = p.HowToUse,
            HowToUseAr = p.HowToUseAr,
            BestServedIn = p.BestServedIn,
            BestServedInAr = p.BestServedInAr,
            StorageTips = p.StorageTips,
            Notes = p.Notes,
            IsFeatured = p.IsFeatured,
            IsActive = p.IsActive,
            Variants = p.Variants.OrderBy(v => v.Price).Select(v => new VariantInput
            {
                Id = v.Id,
                Size = v.Size,
                Sku = v.Sku,
                Price = v.Price,
                Stock = v.StockQuantity,
                IsActive = v.IsActive
            }).ToList(),
            ExistingImages = p.Images.OrderBy(i => i.SortOrder)
                .Select(i => new ImageInput { Id = i.Id, Url = i.ImageUrl }).ToList(),
            MainImageId = p.Images.OrderBy(i => i.SortOrder).FirstOrDefault()?.Id
        };

        private async Task FillCategoriesAsync(ProductEditViewModel vm)
        {
            vm.Categories = await _db.Categories.AsNoTracking().OrderBy(c => c.Id)
                .Select(c => new SelectListItem(c.Name, c.Id.ToString())).ToListAsync();
        }

        // After a failed save: show the saved pictures again (from the database, never from the form)
        private async Task ReloadForFormAsync(ProductEditViewModel vm)
        {
            await FillCategoriesAsync(vm);

            if (vm.Id > 0)
            {
                var removeIds = vm.ExistingImages.Where(i => i.Remove).Select(i => i.Id).ToHashSet();
                vm.ExistingImages = await _db.ProductImages.AsNoTracking()
                    .Where(i => i.ProductId == vm.Id).OrderBy(i => i.SortOrder)
                    .Select(i => new ImageInput { Id = i.Id, Url = i.ImageUrl }).ToListAsync();
                foreach (var image in vm.ExistingImages) image.Remove = removeIds.Contains(image.Id);
            }
            else
            {
                vm.ExistingImages = new List<ImageInput>();
            }
        }

        private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

        private static string Slugify(string text)
        {
            var slug = Regex.Replace(text.ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-');
            return slug.Length == 0 ? "product" : slug;
        }

        // Looks at the first bytes of the file to see what it really is
        private static async Task<string?> DetectImageTypeAsync(Microsoft.AspNetCore.Http.IFormFile file)
        {
            var header = new byte[12];
            await using var stream = file.OpenReadStream();
            var read = await stream.ReadAsync(header, 0, header.Length);
            if (read < 12) return null;

            if (header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF) return ".jpg";
            if (header[0] == 0x89 && header[1] == 0x50 && header[2] == 0x4E && header[3] == 0x47 &&
                header[4] == 0x0D && header[5] == 0x0A && header[6] == 0x1A && header[7] == 0x0A) return ".png";
            if (header[0] == 'R' && header[1] == 'I' && header[2] == 'F' && header[3] == 'F' &&
                header[8] == 'W' && header[9] == 'E' && header[10] == 'B' && header[11] == 'P') return ".webp";
            return null;
        }

        // Saves under a random name, so the visitor's file name is never used
        private async Task<string> StoreImageAsync(Microsoft.AspNetCore.Http.IFormFile file, string ext)
        {
            var folder = Path.Combine(_env.WebRootPath, "uploads", "products");
            Directory.CreateDirectory(folder);

            var name = Guid.NewGuid().ToString("N") + ext;
            await using var target = System.IO.File.Create(Path.Combine(folder, name));
            await file.CopyToAsync(target);
            return "/uploads/products/" + name;
        }

        private void DeleteUploadedFile(string url)
        {
            if (!url.StartsWith("/uploads/products/", StringComparison.Ordinal)) return;   // never touch other files

            var folder = Path.GetFullPath(Path.Combine(_env.WebRootPath, "uploads", "products"));
            var path = Path.GetFullPath(Path.Combine(_env.WebRootPath, url.TrimStart('/').Replace('/', Path.DirectorySeparatorChar)));
            if (path.StartsWith(folder, StringComparison.OrdinalIgnoreCase) && System.IO.File.Exists(path))
                System.IO.File.Delete(path);
        }
    }
}