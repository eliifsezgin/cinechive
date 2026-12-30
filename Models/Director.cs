using System.ComponentModel.DataAnnotations;

namespace Cinechive.Models
{
    /// <summary>Directors tablosu. Admin formunda doğrudan model olarak kullanılır.</summary>
    public class Director
    {
        public int DirectorId { get; set; }

        [Required(ErrorMessage = "Ad soyad zorunludur.")]
        [StringLength(100, MinimumLength = 2, ErrorMessage = "Ad soyad 2-100 karakter olmalıdır.")]
        [Display(Name = "Ad Soyad")]
        public string FullName { get; set; } = string.Empty;

        [Range(1850, 2025, ErrorMessage = "Doğum yılı 1850-2025 arasında olmalıdır.")]
        [Display(Name = "Doğum Yılı")]
        public int? BirthYear { get; set; }

        [StringLength(60, ErrorMessage = "Ülke en fazla 60 karakter olabilir.")]
        [Display(Name = "Ülke")]
        public string? Country { get; set; }

        /// <summary>Yönetmene bağlı film sayısı (GROUP BY ile hesaplanır).</summary>
        public int FilmCount { get; set; }
    }
}
