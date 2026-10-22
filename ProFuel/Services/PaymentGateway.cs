using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using ProFuel.Models;

namespace ProFuel.Services
{
    public class PaymentSettings
    {
        public string PublishableKey { get; set; } = string.Empty;
        public string SecretKey { get; set; } = string.Empty;
        public string WebhookSecret { get; set; } = string.Empty;
    }

    public class PaymentIntentInfo
    {
        public string Id { get; set; } = string.Empty;
        public string ClientSecret { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public long AmountMinor { get; set; }
        public string Currency { get; set; } = string.Empty;
        public string OrderNumber { get; set; } = string.Empty;
        public string Lang { get; set; } = "en";
    }

    public class WebhookEvent
    {
        public string Type { get; set; } = string.Empty;
        public PaymentIntentInfo? Intent { get; set; }
    }

    public interface IPaymentGateway
    {
        bool IsConfigured { get; }
        string PublishableKey { get; }
        Task<PaymentIntentInfo> CreateIntentAsync(Order order, string lang);
        Task<PaymentIntentInfo?> GetIntentAsync(string intentId);
        Task CancelIntentAsync(string intentId);
        WebhookEvent? ParseWebhook(string payload, string? signatureHeader);
    }

    public class StripeGateway : IPaymentGateway
    {
        private readonly HttpClient _http;
        private readonly PaymentSettings _settings;
        private readonly ILogger<StripeGateway> _logger;

        public StripeGateway(HttpClient http, IOptions<PaymentSettings> settings, ILogger<StripeGateway> logger)
        {
            _http = http;
            _settings = settings.Value;
            _logger = logger;

            _http.BaseAddress = new Uri("https://api.stripe.com/");
            if (!string.IsNullOrWhiteSpace(_settings.SecretKey))
            {
                _http.DefaultRequestHeaders.Authorization =
                    new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", _settings.SecretKey.Trim());
            }
        }

        public bool IsConfigured =>
            !string.IsNullOrWhiteSpace(_settings.SecretKey) &&
            !string.IsNullOrWhiteSpace(_settings.PublishableKey);

        public string PublishableKey => _settings.PublishableKey.Trim();

        // AED has 2 decimals, so Stripe wants the amount in fils (AED 149.00 = 14900)
        public static long ToMinor(decimal amount) =>
            (long)Math.Round(amount * 100m, MidpointRounding.AwayFromZero);

        public async Task<PaymentIntentInfo> CreateIntentAsync(Order order, string lang)
        {
            // Try 1: card only (no "Link" sign-in box).
            // Try 2: Stripe's automatic payment methods, in case try 1 is refused.
            var attempts = new (string Name, Dictionary<string, string> Extra)[]
            {
                ("card", new Dictionary<string, string> { ["payment_method_types[]"] = "card" }),
                ("auto", new Dictionary<string, string> { ["automatic_payment_methods[enabled]"] = "true" })
            };

            var lastError = "Stripe refused the payment request.";

            foreach (var attempt in attempts)
            {
                var form = new Dictionary<string, string>
                {
                    ["amount"] = ToMinor(order.Total).ToString(),
                    ["currency"] = "aed",
                    ["description"] = $"ProFuel order {order.OrderNumber}",
                    ["metadata[order_number]"] = order.OrderNumber,
                    ["metadata[lang]"] = lang
                };
                foreach (var pair in attempt.Extra) form[pair.Key] = pair.Value;

                using var request = new HttpRequestMessage(HttpMethod.Post, "v1/payment_intents")
                {
                    Content = new FormUrlEncodedContent(form)
                };
                request.Headers.Add("Idempotency-Key", $"pf-intent-{attempt.Name}-{order.OrderNumber}");

                using var response = await _http.SendAsync(request);
                var json = await response.Content.ReadAsStringAsync();

                if (response.IsSuccessStatusCode)
                    return ParseIntent(json);

                lastError = ReadStripeError(json);
                _logger.LogError("Stripe could not create a payment ({Attempt}): {Body}", attempt.Name, json);

                // A wrong key fails the same way every time, so don't try again
                if (response.StatusCode == HttpStatusCode.Unauthorized) break;
            }

            throw new InvalidOperationException(lastError);
        }

        public async Task<PaymentIntentInfo?> GetIntentAsync(string intentId)
        {
            using var response = await _http.GetAsync($"v1/payment_intents/{Uri.EscapeDataString(intentId)}");
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("Stripe could not find payment {Id}: {Status}", intentId, response.StatusCode);
                return null;
            }
            return ParseIntent(await response.Content.ReadAsStringAsync());
        }

        public async Task CancelIntentAsync(string intentId)
        {
            try
            {
                using var response = await _http.PostAsync(
                    $"v1/payment_intents/{Uri.EscapeDataString(intentId)}/cancel", new FormUrlEncodedContent(new Dictionary<string, string>()));
                if (!response.IsSuccessStatusCode)
                    _logger.LogWarning("Stripe did not cancel payment {Id}: {Status}", intentId, response.StatusCode);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Could not cancel Stripe payment {Id}", intentId);
            }
        }

        // Checks that the message really comes from Stripe, then reads it.
        // Returns null when the signature is wrong or too old.
        public WebhookEvent? ParseWebhook(string payload, string? signatureHeader)
        {
            if (string.IsNullOrWhiteSpace(_settings.WebhookSecret) || string.IsNullOrWhiteSpace(signatureHeader))
                return null;

            string? timestamp = null;
            var signatures = new List<string>();
            foreach (var part in signatureHeader.Split(','))
            {
                var pair = part.Split('=', 2);
                if (pair.Length != 2) continue;
                if (pair[0] == "t") timestamp = pair[1];
                else if (pair[0] == "v1") signatures.Add(pair[1]);
            }

            if (timestamp == null || signatures.Count == 0 || !long.TryParse(timestamp, out var seconds))
                return null;

            // Reject old messages (replay protection): 5 minutes
            if (Math.Abs(DateTimeOffset.UtcNow.ToUnixTimeSeconds() - seconds) > 300)
                return null;

            using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(_settings.WebhookSecret.Trim()));
            var expected = Convert.ToHexString(
                hmac.ComputeHash(Encoding.UTF8.GetBytes($"{timestamp}.{payload}"))).ToLowerInvariant();

            var valid = signatures.Any(s => CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(s), Encoding.UTF8.GetBytes(expected)));
            if (!valid) return null;

            try
            {
                using var doc = JsonDocument.Parse(payload);
                var root = doc.RootElement;
                var evt = new WebhookEvent { Type = root.GetProperty("type").GetString() ?? "" };

                if (evt.Type.StartsWith("payment_intent."))
                {
                    var obj = root.GetProperty("data").GetProperty("object").GetRawText();
                    evt.Intent = ParseIntent(obj);
                }
                return evt;
            }
            catch (Exception ex) when (ex is JsonException || ex is KeyNotFoundException)
            {
                _logger.LogWarning(ex, "Could not read the Stripe webhook body.");
                return null;
            }
        }

        private static string ReadStripeError(string json)
        {
            try
            {
                using var doc = JsonDocument.Parse(json);
                if (doc.RootElement.TryGetProperty("error", out var error) &&
                    error.TryGetProperty("message", out var message))
                {
                    return message.GetString() ?? "Stripe refused the payment request.";
                }
            }
            catch (JsonException) { }
            return "Stripe refused the payment request.";
        }

        private static PaymentIntentInfo ParseIntent(string json)
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            var info = new PaymentIntentInfo
            {
                Id = root.GetProperty("id").GetString() ?? "",
                Status = root.TryGetProperty("status", out var status) ? status.GetString() ?? "" : "",
                AmountMinor = root.TryGetProperty("amount", out var amount) ? amount.GetInt64() : 0,
                Currency = root.TryGetProperty("currency", out var currency) ? currency.GetString() ?? "" : ""
            };

            if (root.TryGetProperty("client_secret", out var secret) && secret.ValueKind == JsonValueKind.String)
                info.ClientSecret = secret.GetString() ?? "";

            if (root.TryGetProperty("metadata", out var meta) && meta.ValueKind == JsonValueKind.Object)
            {
                if (meta.TryGetProperty("order_number", out var number))
                    info.OrderNumber = number.GetString() ?? "";
                if (meta.TryGetProperty("lang", out var lang))
                    info.Lang = lang.GetString() ?? "en";
            }
            return info;
        }
    }
}