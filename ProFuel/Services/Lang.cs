using System.Globalization;

namespace ProFuel.Services
{
    public static class Lang
    {
        public static bool IsArabic =>
            CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ar";

        public static bool IsRtl =>
            CultureInfo.CurrentUICulture.TextInfo.IsRightToLeft;

        // Returns the Arabic text on Arabic pages (if it exists), otherwise the English text
        public static string Pick(string english, string? arabic)
        {
            return IsArabic && !string.IsNullOrWhiteSpace(arabic) ? arabic : english;
        }
    }
}