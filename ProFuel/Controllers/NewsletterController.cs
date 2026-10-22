using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using ProFuel.Data;
using ProFuel.Models;

namespace ProFuel.Controllers
{
    public class NewsletterController : Controller
    {
        private readonly ApplicationDbContext _db;
        private readonly IStringLocalizer<SharedResource> _t;

        public NewsletterController(ApplicationDbContext db, IStringLocalizer<SharedResource> t)
        {
            _db = db;
            _t = t;
        }

        [HttpPost("Newsletter/Subscribe")]
        [EnableRateLimiting("forms")]
        public async Task<IActionResult> Subscribe(string? email, string? website)
        {
            // "website" is a hidden trap field. Real people never fill it, bots do.
            if (!string.IsNullOrEmpty(website))
            {
                TempData["NewsletterMessage"] = _t["Thanks for subscribing!"].Value;
                return BackToForm();
            }

            email = email?.Trim().ToLowerInvariant();

            if (string.IsNullOrWhiteSpace(email) || email.Length > 200 ||
                !new EmailAddressAttribute().IsValid(email))
            {
                TempData["NewsletterError"] = _t["Please enter a valid email address."].Value;
                return BackToForm();
            }

            var alreadySubscribed = await _db.NewsletterSubscribers.AnyAsync(n => n.Email == email);
            if (!alreadySubscribed)
            {
                _db.NewsletterSubscribers.Add(new NewsletterSubscriber { Email = email });
                try
                {
                    await _db.SaveChangesAsync();
                }
                catch (DbUpdateException)
                {
                    // Two clicks at the same time: the email is already saved, nothing to do
                }
            }

            TempData["NewsletterMessage"] = _t["Thanks for subscribing!"].Value;
            return BackToForm();
        }

        private IActionResult BackToForm() => Redirect("/#newsletter");
    }
}