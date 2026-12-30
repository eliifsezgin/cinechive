namespace Cinechive.Models
{
    /// <summary>Users tablosu. PasswordHash/PasswordSalt yalnızca kimlik doğrulamada okunur.</summary>
    public class User
    {
        public int UserId { get; set; }
        public string Username { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public byte[] PasswordHash { get; set; } = Array.Empty<byte>();
        public byte[] PasswordSalt { get; set; } = Array.Empty<byte>();
        public string FullName { get; set; } = string.Empty;
        public string? Bio { get; set; }
        public string? AvatarUrl { get; set; }
        public int RoleId { get; set; }
        public string RoleName { get; set; } = string.Empty;
        public bool IsActive { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime? LastLoginAt { get; set; }

        /// <summary>Listelemelerde alt sorgu ile hesaplanan log sayısı.</summary>
        public int LogCount { get; set; }

        public bool IsAdmin => RoleName == "Admin";
    }
}
