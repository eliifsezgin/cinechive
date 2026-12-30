using System.ComponentModel.DataAnnotations;
using Cinechive.Models;

namespace Cinechive.ViewModels
{
    /// <summary>Admin kullanıcı listesi filtresi.</summary>
    public class UserFilter
    {
        public string? Q { get; set; }
        public int? RoleId { get; set; }
        public bool? IsActive { get; set; }
        public string? Sort { get; set; }
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 10;
    }

    public class AdminUserIndexViewModel
    {
        public UserFilter Filter { get; set; } = new();
        public PagedResult<User> Result { get; set; } = new();
        public List<Role> Roles { get; set; } = new();
    }

    public class AdminUserDetailViewModel
    {
        public User User { get; set; } = new();
        public UserStats Stats { get; set; } = new();
        public List<DiaryLog> RecentLogs { get; set; } = new();
    }

    /// <summary>Admin'in kullanıcıyı güncelleme formu (rol ve aktiflik dahil).</summary>
    public class AdminUserEditViewModel
    {
        public int UserId { get; set; }
        public string Username { get; set; } = string.Empty;

        [Required(ErrorMessage = "E-posta zorunludur.")]
        [EmailAddress(ErrorMessage = "Geçerli bir e-posta adresi giriniz.")]
        [StringLength(100)]
        [Display(Name = "E-posta")]
        public string Email { get; set; } = string.Empty;

        [Required(ErrorMessage = "Ad soyad zorunludur.")]
        [StringLength(100, MinimumLength = 2, ErrorMessage = "Ad soyad 2-100 karakter olmalıdır.")]
        [Display(Name = "Ad Soyad")]
        public string FullName { get; set; } = string.Empty;

        [StringLength(500)]
        [Display(Name = "Hakkında")]
        public string? Bio { get; set; }

        [Required(ErrorMessage = "Rol seçiniz.")]
        [Display(Name = "Rol")]
        public int? RoleId { get; set; }

        [Display(Name = "Aktif")]
        public bool IsActive { get; set; }

        public List<Role> Roles { get; set; } = new();
    }

    public class DirectorIndexViewModel
    {
        public string? Q { get; set; }
        public string? Sort { get; set; }
        public List<Director> Items { get; set; } = new();
    }

    public class GenreIndexViewModel
    {
        public string? Q { get; set; }
        public List<Genre> Items { get; set; } = new();
    }
}
