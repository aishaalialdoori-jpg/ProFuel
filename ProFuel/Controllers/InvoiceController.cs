using Microsoft.AspNetCore.Mvc;
using ProFuel.Services;

namespace ProFuel.Controllers
{
    public class InvoiceController : Controller
    {
        private readonly IOrderService _orders;

        public InvoiceController(IOrderService orders)
        {
            _orders = orders;
        }

        [HttpGet("Invoice")]
        public async Task<IActionResult> Index(string? t)
        {
            var order = await _orders.GetByTokenAsync(t);
            if (order == null) return NotFound();
            return View(order);
        }
    }
}