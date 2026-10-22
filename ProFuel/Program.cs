using System.Globalization;
using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ProFuel;
using ProFuel.Data;
using ProFuel.Models;
using ProFuel.Services;

var builder = WebApplication.CreateBuilder(args);

// Don't tell the world which web server we use
builder.WebHost.ConfigureKestrel(options => options.AddServerHeader = false);

// Behind the hosting provider's proxy: trust its "this was https" and "visitor address" headers
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownNetworks.Clear();
    options.KnownProxies.Clear();
});

// Localization (English + Arabic)
builder.Services.AddLocalization(options => options.ResourcesPath = "Resources");

// MVC (controllers + views) with translated validation messages
builder.Services.AddControllersWithViews(options =>
{
    // Every POST / PUT / DELETE must carry an anti-forgery token.
    // (Only the Stripe webhook opts out, and it checks Stripe's signature instead.)
    options.Filters.Add(new AutoValidateAntiforgeryTokenAttribute());
})
.AddDataAnnotationsLocalization(options =>
{
    options.DataAnnotationLocalizerProvider = (type, factory) =>
        factory.Create(typeof(SharedResource));
});

var supportedCultures = new[] { new CultureInfo("en"), new CultureInfo("ar-AE") };
builder.Services.Configure<RequestLocalizationOptions>(options =>
{
    options.DefaultRequestCulture = new RequestCulture("en");
    options.SupportedCultures = supportedCultures;
    options.SupportedUICultures = supportedCultures;
    options.RequestCultureProviders = new List<IRequestCultureProvider>
    {
        new CookieRequestCultureProvider()
    };
});

// Rate limiting for public forms (contact, newsletter): 8 posts per 10 minutes per visitor
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("forms", httpContext => RateLimitPartition.GetFixedWindowLimiter(
        httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 8,
            Window = TimeSpan.FromMinutes(10),
            QueueLimit = 0
        }));
});

// Store settings (VAT, shipping, currency, guest checkout, invoice details) from appsettings.json
builder.Services.Configure<StoreSettings>(builder.Configuration.GetSection("Store"));

// Email (settings come from User Secrets: Email:Host, Email:Username, ...)
builder.Services.Configure<EmailSettings>(builder.Configuration.GetSection("Email"));
builder.Services.AddTransient<IEmailService, EmailService>();

// Payments (Stripe keys come from User Secrets: Payment:PublishableKey, SecretKey, WebhookSecret)
builder.Services.Configure<PaymentSettings>(builder.Configuration.GetSection("Payment"));
builder.Services.AddHttpClient<IPaymentGateway, StripeGateway>();

// Cart, discount codes, orders, notifications
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<IDiscountService, DiscountService>();
builder.Services.AddScoped<ICartService, CartService>();
builder.Services.AddScoped<IOrderService, OrderService>();
builder.Services.AddScoped<INotificationService, NotificationService>();

// Database
builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseSqlServer(
        builder.Configuration.GetConnectionString("DefaultConnection"),
        sql => sql.EnableRetryOnFailure()));

// Identity: users, roles, hashed passwords, email confirmation, lockout
builder.Services.AddIdentity<ApplicationUser, IdentityRole>(options =>
{
    options.Password.RequiredLength = 8;
    options.Password.RequireDigit = true;
    options.Password.RequireUppercase = true;
    options.Password.RequireLowercase = true;
    options.Password.RequireNonAlphanumeric = false;

    options.User.RequireUniqueEmail = true;
    options.SignIn.RequireConfirmedEmail = true;

    options.Lockout.AllowedForNewUsers = true;
    options.Lockout.MaxFailedAccessAttempts = 5;
    options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
})
.AddEntityFrameworkStores<ApplicationDbContext>()
.AddDefaultTokenProviders()
.AddErrorDescriber<LocalizedIdentityErrorDescriber>();

// Login cookie settings
builder.Services.ConfigureApplicationCookie(options =>
{
    options.LoginPath = "/Account/Login";
    options.LogoutPath = "/Account/Logout";
    options.AccessDeniedPath = "/Account/AccessDenied";
    options.ExpireTimeSpan = TimeSpan.FromDays(14);
    options.SlidingExpiration = true;
    options.Cookie.HttpOnly = true;
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    options.Cookie.SameSite = SameSiteMode.Lax;
});

// Anti-forgery cookie: HTTPS only
builder.Services.AddAntiforgery(options =>
{
    options.Cookie.HttpOnly = true;
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    options.Cookie.SameSite = SameSiteMode.Lax;
});

// Login with Google (only switched on when keys exist in User Secrets)
var googleClientId = builder.Configuration["Authentication:Google:ClientId"];
var googleClientSecret = builder.Configuration["Authentication:Google:ClientSecret"];
if (!string.IsNullOrWhiteSpace(googleClientId) && !string.IsNullOrWhiteSpace(googleClientSecret))
{
    builder.Services.AddAuthentication().AddGoogle(options =>
    {
        options.ClientId = googleClientId;
        options.ClientSecret = googleClientSecret;
    });
}

var app = builder.Build();

// Seed roles, first admin, discount code, and products (safe: never crashes startup)
using (var scope = app.Services.CreateScope())
{
    try
    {
        await DbSeeder.SeedAsync(scope.ServiceProvider);
    }
    catch (Exception ex)
    {
        var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();
        logger.LogError(ex, "Database seeding failed.");
    }
}

app.UseForwardedHeaders();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");   // visitors never see technical details
    app.UseHsts();                            // browsers must use https for this site
}

// Friendly pages for 404, 429, and other empty error answers
app.UseStatusCodePagesWithReExecute("/Home/StatusCode", "?code={0}");

app.UseHttpsRedirection();

// Security headers on every answer
// (To find out what the Content-Security-Policy blocks without breaking anything, rename the
//  header below to "Content-Security-Policy-Report-Only" and read the browser console.)
var csp = string.Join("; ", new[]
{
    "default-src 'self'",
    "script-src 'self' 'unsafe-inline' https://js.stripe.com",
    "style-src 'self' 'unsafe-inline' https://fonts.googleapis.com",
    "font-src 'self' data: https://fonts.gstatic.com",
    "img-src 'self' data: https://*.stripe.com",
    "connect-src 'self' https://api.stripe.com https://*.stripe.com https://*.stripe.network"
        + (app.Environment.IsDevelopment() ? " ws: wss:" : ""),
        "frame-src https://js.stripe.com https://*.stripe.com https://*.stripe.network",
    "frame-ancestors 'none'",
    "base-uri 'self'",
    "object-src 'none'"
});

app.Use(async (context, next) =>
{
    var headers = context.Response.Headers;
    headers["X-Content-Type-Options"] = "nosniff";
    headers["X-Frame-Options"] = "DENY";
    headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
    headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
    headers["Content-Security-Policy"] = csp;
    await next();
});

app.UseStaticFiles();

app.UseRequestLocalization();

app.UseRouting();

app.UseRateLimiter();

app.UseAuthentication();

// When a visitor with a guest cart logs in, merge that cart into their saved cart
app.Use(async (context, next) =>
{
    if (context.User.Identity?.IsAuthenticated == true &&
        context.Request.Cookies.ContainsKey("pf_cart"))
    {
        var userId = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId != null)
        {
            var cart = context.RequestServices.GetRequiredService<ICartService>();
            await cart.MergeGuestCartAsync(userId);
        }
    }
    await next();
});

app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.Run();