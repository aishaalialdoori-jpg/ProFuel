using ProFuel.Models;

namespace ProFuel.Services
{
    public record ShippingRegion(string Key, string English, string Arabic, bool IsWestern);

    public static class ShippingRegions
    {
        public static readonly IReadOnlyList<ShippingRegion> All = new List<ShippingRegion>
        {
            new("abu-dhabi", "Abu Dhabi", "أبوظبي", false),
            new("dubai", "Dubai", "دبي", false),
            new("sharjah", "Sharjah", "الشارقة", false),
            new("ajman", "Ajman", "عجمان", false),
            new("umm-al-quwain", "Umm Al Quwain", "أم القيوين", false),
            new("ras-al-khaimah", "Ras Al Khaimah", "رأس الخيمة", false),
            new("fujairah", "Fujairah", "الفجيرة", false),
            new("western-region", "Abu Dhabi – Western Region (Al Dhafra)", "أبوظبي – المنطقة الغربية (الظفرة)", true)
        };

        public static ShippingRegion? Find(string? key) =>
            All.FirstOrDefault(r => r.Key == key);

        public static decimal Cost(ShippingRegion? region, StoreSettings settings) =>
            region != null && region.IsWestern ? settings.WesternShipping : settings.StandardShipping;
    }
}