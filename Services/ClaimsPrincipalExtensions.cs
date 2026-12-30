using System.Security.Claims;

namespace Cinechive.Services
{
    /// <summary>Oturumdaki kullanıcının claim'lerini okuma kısayolları.</summary>
    public static class ClaimsPrincipalExtensions
    {
        /// <summary>Cookie'deki UserId claim'i. Giriş yoksa 0.</summary>
        public static int GetUserId(this ClaimsPrincipal user)
        {
            string? value = user.FindFirstValue(ClaimTypes.NameIdentifier);
            return int.TryParse(value, out int id) ? id : 0;
        }

        public static string GetUsername(this ClaimsPrincipal user)
        {
            return user.FindFirstValue(ClaimTypes.Name) ?? string.Empty;
        }

        public static bool IsAdmin(this ClaimsPrincipal user)
        {
            return user.IsInRole("Admin");
        }
    }
}
