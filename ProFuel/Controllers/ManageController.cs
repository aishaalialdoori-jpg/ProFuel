using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using ProFuel.Models;
using ProFuel.ViewModels;

namespace ProFuel.Controllers
{
    [Authorize]
    public class ManageController : Controller
    {
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly SignInManager<ApplicationUser> _signInManager;
        private readonly IStringLocalizer<SharedResource> _t;

        public ManageController(UserManager<ApplicationUser> userManager,
            SignInManager<ApplicationUser> signInManager, IStringLocalizer<SharedResource> t)
        {
            _userManager = userManager;
            _signInManager = signInManager;
            _t = t;
        }

        [HttpGet("Manage/Password")]
        public async Task<IActionResult> Password()
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null) return Challenge();

            // People who signed up with Google have no password yet
            ViewData["HasPassword"] = await _userManager.HasPasswordAsync(user);
            return View(new ChangePasswordViewModel());
        }

        [HttpPost("Manage/Password")]
        public async Task<IActionResult> Password(ChangePasswordViewModel vm)
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null) return Challenge();

            ViewData["HasPassword"] = await _userManager.HasPasswordAsync(user);
            if (!ModelState.IsValid) return View(vm);

            var result = await _userManager.ChangePasswordAsync(user, vm.CurrentPassword, vm.NewPassword);
            if (!result.Succeeded)
            {
                foreach (var error in result.Errors)
                    ModelState.AddModelError(string.Empty, error.Description);
                return View(vm);
            }

            // keep this browser logged in with the new password
            await _signInManager.RefreshSignInAsync(user);
            TempData["PasswordChanged"] = _t["Your password was changed."].Value;
            return Redirect("/Manage/Password");
        }
    }
}