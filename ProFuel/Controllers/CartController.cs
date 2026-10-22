using Microsoft.AspNetCore.Mvc;
using ProFuel.Services;

namespace ProFuel.Controllers
{
    public class CartController : Controller
    {
        private readonly ICartService _cart;

        public CartController(ICartService cart)
        {
            _cart = cart;
        }

        // The drawer asks for this each time it opens
        [HttpGet("Cart/Drawer")]
        public async Task<IActionResult> Drawer()
        {
            return PartialView("_CartContents", await _cart.GetCartAsync());
        }

        [HttpPost("Cart/Add"), ValidateAntiForgeryToken]
        public async Task<IActionResult> Add(int variantId, int quantity = 1)
        {
            var result = await _cart.AddAsync(variantId, quantity);
            if (!result.Ok)
                return BadRequest(new { message = result.Message });

            var vm = await _cart.GetCartAsync();
            if (result.Message != null) vm.Notice = result.Message;
            return PartialView("_CartContents", vm);
        }

        [HttpPost("Cart/Update"), ValidateAntiForgeryToken]
        public async Task<IActionResult> Update(int variantId, int quantity)
        {
            var result = await _cart.SetQuantityAsync(variantId, quantity);

            var vm = await _cart.GetCartAsync();
            if (result.Message != null) vm.Notice = result.Message;
            return PartialView("_CartContents", vm);
        }

        [HttpPost("Cart/Remove"), ValidateAntiForgeryToken]
        public async Task<IActionResult> Remove(int variantId)
        {
            await _cart.RemoveAsync(variantId);
            return PartialView("_CartContents", await _cart.GetCartAsync());
        }

        [HttpPost("Cart/ApplyDiscount"), ValidateAntiForgeryToken]
        public async Task<IActionResult> ApplyDiscount(string? code)
        {
            var result = await _cart.ApplyDiscountAsync(code);

            var vm = await _cart.GetCartAsync();
            vm.DiscountMessage = result.Message;
            vm.DiscountError = !result.Ok;
            return PartialView("_CartContents", vm);
        }

        // "Apply" button on the checkout page: applies the code, then returns to checkout
        [HttpPost("Cart/ApplyOffer"), ValidateAntiForgeryToken]
        public async Task<IActionResult> ApplyOffer(string? code)
        {
            var result = await _cart.ApplyDiscountAsync(code);
            TempData["OfferMessage"] = result.Message;
            TempData["OfferError"] = result.Ok ? "0" : "1";
            return Redirect("/Checkout?guest=1");
        }

        [HttpPost("Cart/RemoveDiscount"), ValidateAntiForgeryToken]
        public async Task<IActionResult> RemoveDiscount()
        {
            _cart.RemoveDiscount();
            return PartialView("_CartContents", await _cart.GetCartAsync());
        }
    }
}