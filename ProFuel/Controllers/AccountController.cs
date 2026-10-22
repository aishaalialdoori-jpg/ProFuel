using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Localization;
using ProFuel.Models;
using ProFuel.Services;
using ProFuel.ViewModels;

namespace ProFuel.Controllers
{
    public class AccountController : Controller
    {
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly SignInManager<ApplicationUser> _signInManager;
        private readonly IEmailService _email;
        private readonly IStringLocalizer<SharedResource> _t;
        private readonly IWebHostEnvironment _env;

        public AccountController(
            UserManager<ApplicationUser> userManager,
            SignInManager<ApplicationUser> signInManager,
            IEmailService email,
            IStringLocalizer<SharedResource> t,
            IWebHostEnvironment env)
        {
            _userManager = userManager;
            _signInManager = signInManager;
            _email = email;
            _t = t;
            _env = env;
        }

        // ---------------------------------------------------------------
        // Register
        // ---------------------------------------------------------------
        [HttpGet]
        public IActionResult Register()
        {
            if (User.Identity?.IsAuthenticated == true)
                return RedirectToAction("Index", "Home");
            return View(new RegisterViewModel());
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Register(RegisterViewModel model)
        {
            if (!ModelState.IsValid) return View(model);

            var user = new ApplicationUser
            {
                UserName = model.Email.Trim(),
                Email = model.Email.Trim(),
                FullName = model.FullName.Trim(),
                PhoneNumber = string.IsNullOrWhiteSpace(model.Phone) ? null : model.Phone.Trim(),
                PreferredLanguage = Lang.IsArabic ? "ar" : "en"
            };

            var result = await _userManager.CreateAsync(user, model.Password);
            if (!result.Succeeded)
            {
                // The same message can come twice (email and username are the same), so show each one once
                foreach (var error in result.Errors.DistinctBy(e => e.Description))
                    ModelState.AddModelError(string.Empty, error.Description);
                return View(model);
            }

            // Everyone who registers here is a Customer. Admins cannot be created here.
            await _userManager.AddToRoleAsync(user, "Customer");

            // On your own computer with no email set up: activate the account right away
            if (!_email.IsConfigured && _env.IsDevelopment())
            {
                user.EmailConfirmed = true;
                await _userManager.UpdateAsync(user);

                return MessageView(
                    _t["Account created"].Value,
                    _t["Your account is ready. You can log in now."].Value,
                    _t["Log in"].Value,
                    Url.Action(nameof(Login)));
            }

            await SendConfirmationEmailAsync(user);
            return RedirectToAction(nameof(RegisterConfirmation), new { email = user.Email });
        }

        [HttpGet]
        public IActionResult RegisterConfirmation(string? email)
        {
            return MessageView(
                _t["Check your email"].Value,
                _t["We sent a confirmation link to {0}. Click it to activate your account.", email ?? ""].Value,
                _t["Didn't get the confirmation email?"].Value,
                Url.Action(nameof(ResendConfirmation)),
                TempData["DevLink"] as string);
        }

        // ---------------------------------------------------------------
        // Confirm email / resend
        // ---------------------------------------------------------------
        [HttpGet]
        public async Task<IActionResult> ConfirmEmail(string? userId, string? code)
        {
            if (string.IsNullOrEmpty(userId) || string.IsNullOrEmpty(code))
                return RedirectToAction("Index", "Home");

            var user = await _userManager.FindByIdAsync(userId);
            var token = DecodeToken(code);

            if (user != null && token != null)
            {
                var result = await _userManager.ConfirmEmailAsync(user, token);
                if (result.Succeeded)
                {
                    return MessageView(
                        _t["Email confirmed"].Value,
                        _t["Your account is active. You can log in now."].Value,
                        _t["Log in"].Value,
                        Url.Action(nameof(Login)));
                }
            }

            return MessageView(
                _t["Confirmation failed"].Value,
                _t["This confirmation link is invalid or has expired."].Value,
                _t["Send a new link"].Value,
                Url.Action(nameof(ResendConfirmation)));
        }

        [HttpGet]
        public IActionResult ResendConfirmation() => View(new ResendConfirmationViewModel());

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> ResendConfirmation(ResendConfirmationViewModel model)
        {
            if (!ModelState.IsValid) return View(model);

            string? devLink = null;
            var user = await _userManager.FindByEmailAsync(model.Email.Trim());
            if (user != null && !await _userManager.IsEmailConfirmedAsync(user))
            {
                var link = await SendConfirmationEmailAsync(user);
                if (!_email.IsConfigured && _env.IsDevelopment()) devLink = link;
            }

            // Same answer whether or not the account exists (no information leak)
            return MessageView(
                _t["Check your email"].Value,
                _t["If that account exists and is not confirmed yet, we sent a new confirmation link."].Value,
                devLink: devLink);
        }

        // ---------------------------------------------------------------
        // Login / Logout
        // ---------------------------------------------------------------
        [HttpGet]
        public IActionResult Login(string? returnUrl = null)
        {
            if (User.Identity?.IsAuthenticated == true)
                return RedirectToAction("Index", "Home");

            if (TempData["AuthError"] is string err)
                ModelState.AddModelError(string.Empty, err);

            return View(new LoginViewModel { ReturnUrl = returnUrl });
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Login(LoginViewModel model)
        {
            if (!ModelState.IsValid) return View(model);

            var user = await _userManager.FindByEmailAsync(model.Email.Trim());
            if (user == null)
            {
                ModelState.AddModelError(string.Empty, _t["Invalid email or password."].Value);
                return View(model);
            }

            var result = await _signInManager.PasswordSignInAsync(
                user, model.Password, model.RememberMe, lockoutOnFailure: true);

            if (result.Succeeded)
                return await RedirectAfterLoginAsync(user, model.ReturnUrl);

            if (result.IsLockedOut)
            {
                ModelState.AddModelError(string.Empty,
                    _t["Too many failed attempts. Your account is locked for 15 minutes."].Value);
            }
            else if (result.IsNotAllowed)
            {
                ModelState.AddModelError(string.Empty,
                    _t["Your email isn't confirmed yet. Please check your inbox."].Value);
                ViewData["ShowResend"] = true;
            }
            else
            {
                ModelState.AddModelError(string.Empty, _t["Invalid email or password."].Value);
            }

            return View(model);
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Logout()
        {
            await _signInManager.SignOutAsync();
            return RedirectToAction("Index", "Home");
        }

        [HttpGet]
        public IActionResult AccessDenied()
        {
            return MessageView(
                _t["Access denied"].Value,
                _t["You don't have permission to view this page."].Value,
                _t["Back to home"].Value,
                Url.Action("Index", "Home"));
        }

        // ---------------------------------------------------------------
        // Forgot / reset password
        // ---------------------------------------------------------------
        [HttpGet]
        public IActionResult ForgotPassword() => View(new ForgotPasswordViewModel());

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> ForgotPassword(ForgotPasswordViewModel model)
        {
            if (!ModelState.IsValid) return View(model);

            var user = await _userManager.FindByEmailAsync(model.Email.Trim());
            if (user != null && await _userManager.IsEmailConfirmedAsync(user))
            {
                var token = await _userManager.GeneratePasswordResetTokenAsync(user);
                var code = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));
                var link = Url.Action(nameof(ResetPassword), "Account",
                    new { code, email = user.Email }, Request.Scheme)!;

                var html = EmailTemplates.Build(
                    _t["Reset your password"].Value,
                    _t["We received a request to reset your password. Click the button below to choose a new one. If this was not you, you can ignore this email."].Value,
                    _t["Reset password"].Value,
                    link,
                    _t["If the button doesn't work, copy and paste this link into your browser:"].Value,
                    Lang.IsRtl);

                await _email.SendAsync(user.Email!, _t["Reset your ProFuel password"].Value, html);

                if (!_email.IsConfigured && _env.IsDevelopment())
                    TempData["DevLink"] = link;
            }

            // Same answer whether or not the account exists
            return RedirectToAction(nameof(ForgotPasswordConfirmation));
        }

        [HttpGet]
        public IActionResult ForgotPasswordConfirmation()
        {
            return MessageView(
                _t["Check your email"].Value,
                _t["If an account exists for that email, we sent a link to reset your password."].Value,
                devLink: TempData["DevLink"] as string);
        }

        [HttpGet]
        public IActionResult ResetPassword(string? code, string? email)
        {
            if (string.IsNullOrEmpty(code) || string.IsNullOrEmpty(email))
                return RedirectToAction(nameof(ForgotPassword));

            return View(new ResetPasswordViewModel { Code = code, Email = email });
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> ResetPassword(ResetPasswordViewModel model)
        {
            if (!ModelState.IsValid) return View(model);

            var user = await _userManager.FindByEmailAsync(model.Email.Trim());
            if (user == null)
                return RedirectToAction(nameof(ResetPasswordConfirmation));

            var token = DecodeToken(model.Code);
            if (token == null)
            {
                ModelState.AddModelError(string.Empty, _t["This reset link is invalid or has expired."].Value);
                return View(model);
            }

            var result = await _userManager.ResetPasswordAsync(user, token, model.Password);
            if (result.Succeeded)
                return RedirectToAction(nameof(ResetPasswordConfirmation));

            foreach (var error in result.Errors.DistinctBy(e => e.Description))
                ModelState.AddModelError(string.Empty, error.Description);
            return View(model);
        }

        [HttpGet]
        public IActionResult ResetPasswordConfirmation()
        {
            return MessageView(
                _t["Password changed"].Value,
                _t["You can now log in with your new password."].Value,
                _t["Log in"].Value,
                Url.Action(nameof(Login)));
        }

        // ---------------------------------------------------------------
        // Login with Google
        // ---------------------------------------------------------------
        [HttpPost, ValidateAntiForgeryToken]
        public IActionResult ExternalLogin(string provider, string? returnUrl = null)
        {
            var redirectUrl = Url.Action(nameof(ExternalLoginCallback), "Account", new { returnUrl });
            var properties = _signInManager.ConfigureExternalAuthenticationProperties(provider, redirectUrl);
            return Challenge(properties, provider);
        }

        [HttpGet]
        public async Task<IActionResult> ExternalLoginCallback(string? returnUrl = null, string? remoteError = null)
        {
            if (remoteError != null)
            {
                TempData["AuthError"] = _t["Google sign-in failed. Please try again."].Value;
                return RedirectToAction(nameof(Login));
            }

            var info = await _signInManager.GetExternalLoginInfoAsync();
            if (info == null)
            {
                TempData["AuthError"] = _t["Google sign-in failed. Please try again."].Value;
                return RedirectToAction(nameof(Login));
            }

            // Already linked? Sign in.
            var signIn = await _signInManager.ExternalLoginSignInAsync(
                info.LoginProvider, info.ProviderKey, isPersistent: false, bypassTwoFactor: true);

            if (signIn.Succeeded)
            {
                var linkedUser = await _userManager.FindByLoginAsync(info.LoginProvider, info.ProviderKey);
                return await RedirectAfterLoginAsync(linkedUser!, returnUrl);
            }

            if (signIn.IsLockedOut)
            {
                TempData["AuthError"] = _t["Too many failed attempts. Your account is locked for 15 minutes."].Value;
                return RedirectToAction(nameof(Login));
            }

            // First time with Google: find or create the account
            var email = info.Principal.FindFirstValue(ClaimTypes.Email);
            if (string.IsNullOrEmpty(email))
            {
                TempData["AuthError"] = _t["Google did not share an email address with us."].Value;
                return RedirectToAction(nameof(Login));
            }

            var user = await _userManager.FindByEmailAsync(email);
            if (user == null)
            {
                user = new ApplicationUser
                {
                    UserName = email,
                    Email = email,
                    EmailConfirmed = true,   // Google already verified this email
                    FullName = info.Principal.FindFirstValue(ClaimTypes.Name) ?? email,
                    PreferredLanguage = Lang.IsArabic ? "ar" : "en"
                };

                var created = await _userManager.CreateAsync(user);
                if (!created.Succeeded)
                {
                    TempData["AuthError"] = _t["Google sign-in failed. Please try again."].Value;
                    return RedirectToAction(nameof(Login));
                }

                await _userManager.AddToRoleAsync(user, "Customer");
            }
            else if (!user.EmailConfirmed)
            {
                user.EmailConfirmed = true;
                await _userManager.UpdateAsync(user);
            }

            await _userManager.AddLoginAsync(user, info);
            await _signInManager.SignInAsync(user, isPersistent: false);
            return await RedirectAfterLoginAsync(user, returnUrl);
        }

        // ---------------------------------------------------------------
        // Helpers
        // ---------------------------------------------------------------
        private async Task<IActionResult> RedirectAfterLoginAsync(ApplicationUser user, string? returnUrl)
        {
            if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl))
                return LocalRedirect(returnUrl);

            if (await _userManager.IsInRoleAsync(user, "Admin"))
                return Redirect("~/Admin");

            return RedirectToAction("Index", "Home");
        }

        private async Task<string> SendConfirmationEmailAsync(ApplicationUser user)
        {
            var token = await _userManager.GenerateEmailConfirmationTokenAsync(user);
            var code = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));
            var link = Url.Action(nameof(ConfirmEmail), "Account",
                new { userId = user.Id, code }, Request.Scheme)!;

            var html = EmailTemplates.Build(
                _t["Confirm your email"].Value,
                _t["Welcome to ProFuel! Please confirm your email address to activate your account."].Value,
                _t["Confirm email"].Value,
                link,
                _t["If the button doesn't work, copy and paste this link into your browser:"].Value,
                Lang.IsRtl);

            await _email.SendAsync(user.Email!, _t["Confirm your ProFuel email"].Value, html);
            return link;
        }

        private static string? DecodeToken(string? code)
        {
            if (string.IsNullOrEmpty(code)) return null;
            try
            {
                return Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(code));
            }
            catch (FormatException)
            {
                return null;
            }
        }

        private IActionResult MessageView(string title, string text,
            string? linkText = null, string? linkUrl = null, string? devLink = null)
        {
            return View("Message", new MessageViewModel
            {
                Title = title,
                Text = text,
                LinkText = linkText,
                LinkUrl = linkUrl,
                DevLink = devLink
            });
        }
    }
}