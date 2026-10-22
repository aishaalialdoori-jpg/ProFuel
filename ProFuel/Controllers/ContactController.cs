using System.Net;
using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using ProFuel.Data;
using ProFuel.Models;
using ProFuel.Services;
using ProFuel.ViewModels;

namespace ProFuel.Controllers
{
    public class ContactController : Controller
    {
        private readonly ApplicationDbContext _db;
        private readonly IEmailService _email;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly StoreSettings _store;
        private readonly IStringLocalizer<SharedResource> _t;

        public ContactController(ApplicationDbContext db, IEmailService email,
            UserManager<ApplicationUser> userManager, IOptions<StoreSettings> store,
            IStringLocalizer<SharedResource> t)
        {
            _db = db;
            _email = email;
            _userManager = userManager;
            _store = store.Value;
            _t = t;
        }

        [HttpGet("Contact")]
        public async Task<IActionResult> Index()
        {
            var form = new ContactForm();

            // Logged-in customers don't need to retype their details
            if (User.Identity?.IsAuthenticated == true)
            {
                var user = await _userManager.GetUserAsync(User);
                if (user != null)
                {
                    form.Name = user.FullName;
                    form.Email = user.Email ?? "";
                    form.Phone = user.PhoneNumber;
                }
            }
            return View(form);
        }

        [HttpPost("Contact")]
        [EnableRateLimiting("forms")]
        public async Task<IActionResult> Index(ContactForm form, string? website)
        {
            // "website" is a hidden trap field: real people never fill it, bots do
            if (!string.IsNullOrEmpty(website))
            {
                TempData["ContactSent"] = _t["Thank you! We received your message and will reply soon."].Value;
                return Redirect("/Contact");
            }

            if (!ModelState.IsValid) return View(form);

            var message = new ContactMessage
            {
                Name = form.Name.Trim(),
                Email = form.Email.Trim(),
                Phone = string.IsNullOrWhiteSpace(form.Phone) ? null : form.Phone.Trim(),
                Comment = form.Comment.Trim()
            };
            _db.ContactMessages.Add(message);
            await _db.SaveChangesAsync();

            // Also email the shop owner, when an address is set
            if (!string.IsNullOrWhiteSpace(_store.SupportEmail))
            {
                var html = $@"<div style='font-family:Arial,sans-serif;font-size:15px;line-height:1.6;'>
<h2 style='margin:0 0 12px 0;'>New message from the ProFuel contact form</h2>
<p><strong>Name:</strong> {WebUtility.HtmlEncode(message.Name)}<br />
<strong>Email:</strong> {WebUtility.HtmlEncode(message.Email)}<br />
<strong>Phone:</strong> {WebUtility.HtmlEncode(message.Phone ?? "-")}</p>
<p style='padding:12px;background:#FAF7F2;border-radius:8px;'>{WebUtility.HtmlEncode(message.Comment).Replace("\n", "<br />")}</p>
<p>Open the Messages screen in the admin dashboard to reply.</p>
</div>";
                await _email.SendAsync(_store.SupportEmail, $"New message from {message.Name}", html);
            }

            TempData["ContactSent"] = _t["Thank you! We received your message and will reply soon."].Value;
            return Redirect("/Contact");
        }
    }
}