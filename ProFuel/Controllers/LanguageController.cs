using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc;

namespace ProFuel.Controllers
{
    public class LanguageController : Controller
    {
        private static readonly string[] SupportedCultures = { "en", "ar-AE" };

        [HttpGet]
        public IActionResult Set(string culture, string? returnUrl = null)
        {
            // Only accept cultures we support
            if (!SupportedCultures.Contains(culture))
                culture = "en";

            Response.Cookies.Append(
                CookieRequestCultureProvider.DefaultCookieName,
                CookieRequestCultureProvider.MakeCookieValue(new RequestCulture(culture)),
                new CookieOptions
                {
                    Expires = DateTimeOffset.UtcNow.AddYears(1),
                    IsEssential = true,
                    HttpOnly = true,
                    SameSite = SameSiteMode.Lax,
                    Secure = Request.IsHttps
                });

            // Only redirect to our own pages (prevents open-redirect attacks)
            if (string.IsNullOrEmpty(returnUrl) || !Url.IsLocalUrl(returnUrl))
                returnUrl = "/";

            return LocalRedirect(returnUrl);
        }
    }
}