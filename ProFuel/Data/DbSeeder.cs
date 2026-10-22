using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using ProFuel.Models;

namespace ProFuel.Data
{
    public static class DbSeeder
    {
      
        public static async Task SeedAsync(IServiceProvider services)
        {
            var context = services.GetRequiredService<ApplicationDbContext>();
            var userManager = services.GetRequiredService<UserManager<ApplicationUser>>();
            var roleManager = services.GetRequiredService<RoleManager<IdentityRole>>();

            // Database is created by Update-Database; skip quietly if it isn't there yet
            if (!await context.Database.CanConnectAsync()) return;

            // 1. Roles
            foreach (var role in new[] { "Admin", "Customer" })
            {
                if (!await roleManager.RoleExistsAsync(role))
                    await roleManager.CreateAsync(new IdentityRole(role));
            }

            var config = services.GetRequiredService<IConfiguration>();
            var adminEmail = config["Admin:Email"] ?? "admin@profuel.com";
            var adminPassword = config["Admin:Password"];

            if (!string.IsNullOrWhiteSpace(adminPassword))
            {
                var admin = await userManager.FindByEmailAsync(adminEmail);
                if (admin == null)
                {
                    admin = new ApplicationUser
                    {
                        UserName = adminEmail,
                        Email = adminEmail,
                        FullName = "ProFuel Admin",
                        EmailConfirmed = true
                    };
                    var result = await userManager.CreateAsync(admin, adminPassword);
                    if (result.Succeeded)
                        await userManager.AddToRoleAsync(admin, "Admin");
                }
            }

            // 3. Welcome discount code (15%, first order only, once per customer)
            if (!await context.DiscountCodes.AnyAsync())
            {
                context.DiscountCodes.Add(new DiscountCode
                {
                    Code = "WELCOME15",
                    PercentOff = 15,
                    FirstOrderOnly = true,
                    OneUsePerCustomer = true,
                    IsPublic = true,
                    IsActive = true
                });
                await context.SaveChangesAsync();
            }

            // 4. Catalog (only if empty)
            if (await context.Categories.AnyAsync()) return;

            var unflavored = new Category { Name = "Unflavored", NameAr = "بدون نكهة", Slug = "unflavored" };
            var sweet = new Category { Name = "Sweet Flavors", NameAr = "نكهات حلوة", Slug = "sweet" };
            var savory = new Category { Name = "Savory Flavors", NameAr = "نكهات مالحة", Slug = "savory" };
            context.Categories.AddRange(unflavored, sweet, savory);
            await context.SaveChangesAsync();

            const string storage = "Store in a cool, dry place away from direct sunlight. Keep the lid tightly closed after each use.";

            Product Make(Category cat, string name, string nameAr, int calories, int carbs, decimal fat,
                         string ingredients, string servedIn, string howToUse, string allergens,
                         string notes, string? dietaryNote, bool featured, decimal price1Kg, decimal price2Kg)
            {
                var slug = name.ToLower().Replace(" ", "-");
                var product = new Product
                {
                    Name = name,
                    NameAr = nameAr,
                    Slug = slug,
                    CategoryId = cat.Id,
                    Description = $"ProFuel {name} whey protein isolate. {notes}. Delivers 25g of protein and {calories} calories per serving.",
                    Ingredients = ingredients,
                    AllergenInfo = allergens,
                    DietaryNote = dietaryNote,
                    IsVegetarian = true,
                    IsVegan = false,
                    IsGlutenFree = true,
                    ProteinPerServing = 25,
                    Calories = calories,
                    CarbsGrams = carbs,
                    FatGrams = fat,
                    HowToUse = howToUse,
                    BestServedIn = servedIn,
                    StorageTips = storage,
                    Notes = notes,
                    IsFeatured = featured
                };

                product.Images.Add(new ProductImage { ImageUrl = "/images/placeholder.svg", SortOrder = 0 });
                product.Variants.Add(new ProductVariant
                {
                    Size = "1kg",
                    Flavor = name,
                    Sku = $"PF-{slug.ToUpper()}-1KG",
                    Price = price1Kg,
                    StockQuantity = 50
                });
                product.Variants.Add(new ProductVariant
                {
                    Size = "2kg",
                    Flavor = name,
                    Sku = $"PF-{slug.ToUpper()}-2KG",
                    Price = price2Kg,
                    StockQuantity = 30
                });
                return product;
            }

            var products = new List<Product>
            {
                Make(unflavored, "Unflavored", "بدون نكهة", 110, 1, 0.5m,
                    "Whey protein isolate",
                    "Smoothies, coffee, oatmeal, baking, soups, sauces",
                    "1 scoop (30g) with 8–12 oz liquid of choice",
                    "Contains: Milk",
                    "Zero additives, zero sweeteners — the blank canvas", null, true, 139, 259),

                Make(sweet, "Chocolate", "شوكولاتة", 130, 3, 1.5m,
                    "Whey protein isolate, cocoa powder, natural chocolate flavor, stevia/monk fruit, sea salt",
                    "Milk, water, coffee, smoothies, protein oats",
                    "1 scoop with 8–12 oz cold liquid; shake 20–30 sec",
                    "Contains: Milk",
                    "Classic, rich, not overly sweet", null, true, 149, 279),

                Make(sweet, "Vanilla", "فانيليا", 125, 2, 1m,
                    "Whey protein isolate, natural vanilla flavor, stevia/monk fruit, sea salt",
                    "Milk, water, coffee, smoothies, yogurt bowls",
                    "1 scoop with 8–12 oz liquid",
                    "Contains: Milk",
                    "Smooth, versatile, pairs with everything", null, true, 149, 279),

                Make(sweet, "Caramel", "كراميل", 135, 4, 1.5m,
                    "Whey protein isolate, natural caramel flavor, caramel powder, stevia/monk fruit, sea salt",
                    "Milk, coffee, lattes, milkshakes",
                    "1 scoop with 8–12 oz liquid; great in iced coffee",
                    "Contains: Milk",
                    "Dessert-style, rich and buttery", null, true, 149, 279),

                Make(sweet, "Strawberry", "فراولة", 130, 4, 1m,
                    "Whey protein isolate, freeze-dried strawberry powder, natural strawberry flavor, stevia/monk fruit, citric acid",
                    "Water, milk, smoothies, yogurt",
                    "1 scoop with 8–12 oz cold liquid",
                    "Contains: Milk",
                    "Fruity, refreshing, not artificial-tasting", null, false, 149, 279),

                Make(sweet, "Cheesecake", "تشيز كيك", 140, 5, 2m,
                    "Whey protein isolate, cream cheese powder, natural cheesecake flavor, stevia/monk fruit, sea salt",
                    "Milk, water, as a dessert drink",
                    "1 scoop with 8–12 oz liquid; add graham cracker for a crust vibe",
                    "Contains: Milk",
                    "Tastes like dessert, great with berries on top",
                    "Gluten-free: check the cream cheese powder source. Vegetarian: verify the cream cheese powder uses microbial rennet, not animal rennet.",
                    true, 149, 279),

                Make(sweet, "Mixed Berries", "توت مشكل", 130, 5, 1m,
                    "Whey protein isolate, freeze-dried berry blend (strawberry, blueberry, raspberry), natural berry flavor, stevia/monk fruit, citric acid",
                    "Water, milk, smoothies, acai bowls",
                    "1 scoop with 8–12 oz cold liquid",
                    "Contains: Milk",
                    "Bright, antioxidant-rich, smoothie favorite", null, false, 149, 279),

                Make(savory, "Cheese", "جبنة", 120, 2, 1m,
                    "Whey protein isolate, cheddar cheese powder, sea salt, natural cheese flavor",
                    "Soups, sauces, mashed cauliflower, baked goods, casseroles",
                    "1 scoop mixed into 8–12 oz warm (not boiling) liquid or food",
                    "Contains: Milk",
                    "Savory, cheesy, great for low-carb cooking",
                    "Vegetarian: verify the cheese powder uses microbial rennet, not animal rennet.",
                    false, 159, 299),

                Make(savory, "Ranch", "رانش", 125, 3, 1.5m,
                    "Whey protein isolate, buttermilk powder, garlic powder, onion powder, dill, parsley, chives, sea salt, black pepper",
                    "Dips, dressings, chicken coating, veggie dip, casseroles",
                    "1 scoop into 8–12 oz liquid or mix into Greek yogurt for dip",
                    "Contains: Milk",
                    "Tangy, herby, perfect for savory protein", null, false, 159, 299),

                Make(savory, "Barbecue", "باربكيو", 130, 4, 1m,
                    "Whey protein isolate, tomato powder, smoked paprika, brown sugar (or monk fruit), garlic powder, onion powder, chili powder, sea salt, apple cider vinegar powder",
                    "Marinades, rubs, sauces, chili, baked beans",
                    "1 scoop into 8–12 oz liquid or use as dry rub",
                    "Contains: Milk",
                    "Smoky, sweet, tangy — bold flavor", null, false, 159, 299),

                Make(savory, "Carbonara", "كاربونارا", 140, 4, 2m,
                    "Whey protein isolate, parmesan cheese powder, egg yolk powder, black pepper, garlic powder, sea salt",
                    "Pasta sauces, creamy dishes, soups, casseroles",
                    "1 scoop into 8–12 oz warm liquid; stir into pasta",
                    "Contains: Milk, Egg",
                    "Rich, creamy, Italian-inspired",
                    "Vegetarian: egg is allowed; verify the parmesan uses microbial rennet, since traditional parmesan uses animal rennet.",
                    false, 159, 299),

                Make(savory, "Alfredo", "ألفريدو", 140, 3, 2m,
                    "Whey protein isolate, parmesan cheese powder, butter powder, garlic powder, white pepper, sea salt",
                    "Creamy pasta, soups, casseroles, vegetable bakes",
                    "1 scoop into 8–12 oz warm liquid; mix into sauces",
                    "Contains: Milk",
                    "Creamy, garlicky, comfort-food flavor",
                    "Vegetarian: verify the parmesan uses microbial rennet, not animal rennet.",
                    false, 159, 299),

                Make(savory, "Tomato Sauce", "صلصة الطماطم", 125, 5, 1m,
                    "Whey protein isolate, tomato powder, basil, oregano, garlic powder, onion powder, sea salt, citric acid",
                    "Soups, pasta sauce, pizza sauce, chili, tomato-based dishes",
                    "1 scoop into 8–12 oz warm liquid or stir into tomato-based dishes",
                    "Contains: Milk",
                    "Herbaceous, tangy, Italian-style", null, false, 159, 299)
            };

            context.Products.AddRange(products);
            await context.SaveChangesAsync();
        }
    }
}