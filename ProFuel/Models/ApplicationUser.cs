using Microsoft.AspNetCore.Identity;

namespace ProFuel.Models
{
    public class ApplicationUser : IdentityUser
    {
        public string FullName { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public string PreferredLanguage { get; set; } = "en";

        // "Save this information for next time" (checkout)
        public string? SavedFirstName { get; set; }
        public string? SavedLastName { get; set; }
        public string? SavedAddress { get; set; }
        public string? SavedApartment { get; set; }
        public string? SavedCity { get; set; }
        public string? SavedEmirate { get; set; }
    }
}