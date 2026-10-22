using System.Globalization;

namespace ProFuel.Services
{
    public static class Money
    {
        // Always "AED 149.00" with Western digits, in English and Arabic
        public static string Format(decimal amount, string currency = "AED")
        {
            return $"{currency} {amount.ToString("N2", CultureInfo.InvariantCulture)}";
        }
    }
}