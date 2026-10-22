using Microsoft.AspNetCore.Mvc;
using ProFuel.Services;

namespace ProFuel.ViewComponents
{
    public class CartCountViewComponent : ViewComponent
    {
        private readonly ICartService _cart;

        public CartCountViewComponent(ICartService cart)
        {
            _cart = cart;
        }

        public async Task<IViewComponentResult> InvokeAsync()
        {
            var count = await _cart.CountAsync();
            return View(count);
        }
    }
}