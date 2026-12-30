using System.ComponentModel.DataAnnotations;

namespace Cinechive.Models
{
    /// <summary>Genres tablosu. Admin formunda doğrudan model olarak kullanılır.</summary>
    public class Genre
    {
        public int GenreId { get; set; }

        [Required(ErrorMessage = "Tür adı zorunludur.")]
        [StringLength(50, MinimumLength = 2, ErrorMessage = "Tür adı 2-50 karakter olmalıdır.")]
        [Display(Name = "Tür Adı")]
        public string GenreName { get; set; } = string.Empty;

        /// <summary>Bu türdeki film sayısı.</summary>
        public int FilmCount { get; set; }
    }
}
