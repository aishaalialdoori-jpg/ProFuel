using Microsoft.AspNetCore.Mvc;

namespace ProFuel.Controllers
{
    public class HomeController : Controller
    {
        public IActionResult Index() => View();

        // The old template "Privacy" address now leads to the real policy page
        [HttpGet("Privacy")]
        public IActionResult Privacy() => RedirectToActionPermanent("Privacy", "Policies");

        // Shown when something unexpected breaks (no technical details are shown to visitors)
        [IgnoreAntiforgeryToken]
        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult Error() => View();

        // Shown for 404, 429 and other error codes
        [Route("Home/StatusCode")]
        [IgnoreAntiforgeryToken]
        public IActionResult StatusCode(int code = 404)
        {
            Response.StatusCode = code;
            return View(code);
        }
    }
}