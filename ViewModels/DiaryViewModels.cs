using System.ComponentModel.DataAnnotations;
using Cinechive.Models;

namespace Cinechive.ViewModels
{
    /// <summary>Tarih bugünden ileri olamaz.</summary>
    public class NotFutureDateAttribute : ValidationAttribute
    {
        public NotFutureDateAttribute() : base("İzleme tarihi gelecekte olamaz.") { }

        public override bool IsValid(object? value)
        {
            if (value is DateTime date)
            {
                return date.Date <= DateTime.Today;
            }
            return true;
        }
    }

    /// <summary>
    /// Log oluşturma/düzenleme formu. Puan, kültür (virgül/nokta) sorunlarından kaçınmak için
    /// "yarım yıldız" cinsinden tam sayı olarak taşınır: 1 = 0.5 yıldız ... 10 = 5.0 yıldız.
    /// </summary>
    public class DiaryFormViewModel
    {
        public int LogId { get; set; }

        [Required(ErrorMessage = "Film seçiniz.")]
        [Display(Name = "Film")]
        public int? FilmId { get; set; }

        public string? FilmTitle { get; set; }
        public int? FilmYear { get; set; }

        [Required(ErrorMessage = "İzleme tarihi zorunludur.")]
        [DataType(DataType.Date)]
        [NotFutureDate]
        [Display(Name = "İzleme Tarihi")]
        public DateTime? WatchedDate { get; set; }

        [Required(ErrorMessage = "Puan seçiniz.")]
        [Range(1, 10, ErrorMessage = "Puan 0.5 ile 5.0 yıldız arasında olmalıdır.")]
        [Display(Name = "Puan")]
        public int? RatingHalfStars { get; set; }

        [StringLength(2000, ErrorMessage = "İnceleme en fazla 2000 karakter olabilir.")]
        [Display(Name = "İnceleme")]
        public string? ReviewText { get; set; }

        [Display(Name = "Tekrar izleme")]
        public bool IsRewatch { get; set; }

        [Display(Name = "Spoiler içeriyor")]
        public bool ContainsSpoiler { get; set; }

        // ---- Anı günlüğü (özel, isteğe bağlı) ----
        [StringLength(150, ErrorMessage = "En fazla 150 karakter olabilir.")]
        [Display(Name = "Kiminle?")]
        public string? Company { get; set; }

        [StringLength(100, ErrorMessage = "En fazla 100 karakter olabilir.")]
        [Display(Name = "Nerede?")]
        public string? Place { get; set; }

        [Range(1, 8, ErrorMessage = "Listeden bir ruh hâli seç.")]
        [Display(Name = "Ruh hâlin")]
        public int? Mood { get; set; }

        [StringLength(500, ErrorMessage = "Özel not en fazla 500 karakter olabilir.")]
        [Display(Name = "Özel not")]
        public string? MemoryNote { get; set; }

        public List<string> KnownCompanies { get; set; } = new();
        public List<string> KnownPlaces { get; set; } = new();
        public bool HasMemory => !string.IsNullOrWhiteSpace(Company) || !string.IsNullOrWhiteSpace(Place) || Mood.HasValue || !string.IsNullOrWhiteSpace(MemoryNote);

        /// <summary>Film önceden seçilmemişse açılır listede gösterilecek filmler.</summary>
        public List<FilmShortItem> Films { get; set; } = new();
    }

    public class DiaryFilter
    {
        public string? Q { get; set; }
        public int? MinStars { get; set; }
        public int? Year { get; set; }
        public bool? Rewatch { get; set; }
        public string? Sort { get; set; }
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 10;
    }

    public class DiaryIndexViewModel
    {
        public DiaryFilter Filter { get; set; } = new();
        public PagedResult<DiaryLog> Result { get; set; } = new();
        public List<int> Years { get; set; } = new();
    }

    /// <summary>Admin moderasyon filtresi.</summary>
    public class ReviewFilter
    {
        public string? Q { get; set; }
        public bool? Spoiler { get; set; }
        public int? Stars { get; set; }
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 15;
    }

    public class ReviewIndexViewModel
    {
        public ReviewFilter Filter { get; set; } = new();
        public PagedResult<DiaryLog> Result { get; set; } = new();
    }
}
