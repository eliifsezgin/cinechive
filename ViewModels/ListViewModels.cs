using System.ComponentModel.DataAnnotations;
using Cinechive.Models;

namespace Cinechive.ViewModels
{
    /// <summary>Özel liste oluşturma/düzenleme formu (Öncelik 2).</summary>
    public class ListFormViewModel
    {
        public int ListId { get; set; }

        [Required(ErrorMessage = "Liste adı zorunludur.")]
        [StringLength(100, MinimumLength = 2, ErrorMessage = "Liste adı 2-100 karakter olmalıdır.")]
        [Display(Name = "Liste Adı")]
        public string ListName { get; set; } = string.Empty;

        [StringLength(500, ErrorMessage = "Açıklama en fazla 500 karakter olabilir.")]
        [Display(Name = "Açıklama")]
        public string? Description { get; set; }

        [Display(Name = "Herkese açık")]
        public bool IsPublic { get; set; } = true;
    }

    public class ListDetailViewModel
    {
        public UserList List { get; set; } = new();
        public List<ListItem> Items { get; set; } = new();
        public bool IsOwner { get; set; }
        public List<FilmShortItem> AvailableFilms { get; set; } = new();
    }
}
