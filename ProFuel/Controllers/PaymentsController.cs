using Microsoft.AspNetCore.Mvc;
using ProFuel.Services;

namespace ProFuel.Controllers
{
    public class PaymentsController : Controller
    {
        private readonly IPaymentGateway _gateway;
        private readonly IOrderService _orders;
        private readonly ILogger<PaymentsController> _logger;

        public PaymentsController(IPaymentGateway gateway, IOrderService orders, ILogger<PaymentsController> logger)
        {
            _gateway = gateway;
            _orders = orders;
            _logger = logger;
        }

        // Stripe calls this address after a payment. No login or anti-forgery token is possible here,
        // so security comes from the signature check inside ParseWebhook.
        [HttpPost("Payments/Webhook")]
        [IgnoreAntiforgeryToken]
        public async Task<IActionResult> Webhook()
        {
            string payload;
            using (var reader = new StreamReader(Request.Body))
            {
                payload = await reader.ReadToEndAsync();
            }

            var evt = _gateway.ParseWebhook(payload, Request.Headers["Stripe-Signature"].ToString());
            if (evt == null)
            {
                _logger.LogWarning("Rejected a webhook with a missing or wrong signature.");
                return BadRequest();
            }

            if (evt.Type == "payment_intent.succeeded" && evt.Intent != null &&
                !string.IsNullOrEmpty(evt.Intent.OrderNumber))
            {
                await _orders.MarkPaidAsync(evt.Intent.OrderNumber, evt.Intent.AmountMinor,
                                            evt.Intent.Currency, evt.Intent.Lang);
            }
            else if (evt.Type == "payment_intent.payment_failed" && evt.Intent != null)
            {
                // The customer can try another card on the same payment page, so we only note it.
                _logger.LogInformation("Payment attempt failed for order {Number}", evt.Intent.OrderNumber);
            }

            return Ok();   // always answer 200 for messages we understand, so Stripe stops retrying
        }
    }
}