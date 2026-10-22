using Microsoft.AspNetCore.Mvc;

namespace ProFuel.Controllers
{
    public class PoliciesController : Controller
    {
        [HttpGet("Policies/Refund")]
        public IActionResult Refund() => View();

        [HttpGet("Policies/Shipping")]
        public IActionResult Shipping() => View();

        [HttpGet("Policies/Privacy")]
        public IActionResult Privacy() => View();

        [HttpGet("Policies/Terms")]
        public IActionResult Terms() => View();
    }
}