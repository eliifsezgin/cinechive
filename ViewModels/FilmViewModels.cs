using System.ComponentModel.DataAnnotations;
using Cinechive.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace Cinechive.ViewModels
{
    /// <summary>Film listeleme filtresi (kullanıcı Keşfet ve admin film listesi ortak kullanır).</summary>
    public class FilmFilter
    {
        public string? Q { get; set; }
        public int? GenreId { get; set; }
        public int? DirectorId { get; set; }
        public int? YearFrom { get; set; }
        public int? YearTo { get; set; }
        public string? Sort { get; set; }
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 12;
    }

    /// <summary>Film kartı / tablo satırı.</summary>
    public class FilmListItem
    {
        public int FilmId { get; set; }
        public string Title { get; set; } = string.Empty;
        public string? OriginalTitle { get; set; }
        public int ReleaseYear { get; set; }
        public int DurationMinutes { get; set; }
        public string DirectorName { get; set; } = string.Empty;
        public string? GenreNames { get; set; }
        public decimal? AvgRating { get; set; }
        public int LogCount { get; set; }
        public DateTime CreatedAt { get; set; }
        public string? PosterUrl { get; set; }
    }

    /// <summary>Watchlist / beğeni / liste ekranlarında kısa film satırı.</summary>
    public class FilmShortItem
    {
        public int FilmId { get; set; }
        public string Title { get; set; } = string.Empty;
        public int ReleaseYear { get; set; }
        public int DurationMinutes { get; set; }
        public string DirectorName { get; set; } = string.Empty;
        public DateTime AddedAt { get; set; }
        public string? PosterUrl { get; set; }
    }

    public class FilmIndexViewModel
    {
        public FilmFilter Filter { get; set; } = new();
        public PagedResult<FilmListItem> Result { get; set; } = new();
        public List<Genre> Genres { get; set; } = new();
        public List<Director> Directors { get; set; } = new();
    }

    /// <summary>Film detay sayfası: bilgiler, istatistikler, puan dağılımı, incelemeler.</summary>
    public class FilmDetailViewModel
    {
        public Film Film { get; set; } = new();
        public decimal? AvgRating { get; set; }
        public int LogCount { get; set; }
        public int LikeCount { get; set; }
        public int WatchlistCount { get; set; }
        /// <summary>Anahtar: puan (0.5 - 5.0), değer: o puanı veren log sayısı.</summary>
        public Dictionary<decimal, int> RatingDistribution { get; set; } = new();
        public PagedResult<DiaryLog> Reviews { get; set; } = new();
        public bool IsInWatchlist { get; set; }
        public bool IsLiked { get; set; }
        public int MyLogCount { get; set; }
        public int ChatMessageCount { get; set; }
        public int ChatPeopleCount { get; set; }
        public List<UserList> MyLists { get; set; } = new();
        /// <summary>Ortak tür / aynı yönetmen puanına göre benzer filmler (yerel veri tabanından).</summary>
        public List<FilmListItem> Similar { get; set; } = new();
        /// <summary>TMDB'den oyuncular ve fragman (film eşleşmişse ve TMDB erişilebilirse).</summary>
        public Cinechive.Services.TmdbFilmExtras? Extras { get; set; }
    }

    /// <summary>Admin film ekleme/güncelleme formu. Çoklu tür seçimi SelectedGenreIds ile gelir.</summary>
    public class FilmFormViewModel
    {
        public int FilmId { get; set; }

        [Required(ErrorMessage = "Film adı zorunludur.")]
        [StringLength(200, ErrorMessage = "Film adı en fazla 200 karakter olabilir.")]
        [Display(Name = "Film Adı")]
        public string Title { get; set; } = string.Empty;

        [StringLength(200, ErrorMessage = "Orijinal ad en fazla 200 karakter olabilir.")]
        [Display(Name = "Orijinal Adı")]
        public string? OriginalTitle { get; set; }

        [Required(ErrorMessage = "Yıl zorunludur.")]
        [Range(1888, 2100, ErrorMessage = "Yıl 1888-2100 arasında olmalıdır.")]
        [Display(Name = "Yapım Yılı")]
        public int? ReleaseYear { get; set; }

        [Required(ErrorMessage = "Süre zorunludur.")]
        [Range(1, 600, ErrorMessage = "Süre 1-600 dakika arasında olmalıdır.")]
        [Display(Name = "Süre (dk)")]
        public int? DurationMinutes { get; set; }

        [StringLength(1000, ErrorMessage = "Özet en fazla 1000 karakter olabilir.")]
        [Display(Name = "Özet")]
        public string? Synopsis { get; set; }

        /// <summary>
        /// Veri tabanına yazılacak son afiş yolu ("/posters/..." veya "https://...").
        /// Formdan BAĞLANMAZ (BindNever): değeri controller, mevcut kayıt + yükleme/bağlantı/kaldır seçimine göre belirler.
        /// </summary>
        [BindNever]
        public string? PosterUrl { get; set; }

        [StringLength(500, ErrorMessage = "Bağlantı en fazla 500 karakter olabilir.")]
        [Display(Name = "Afiş bağlantısı (https://)")]
        public string? PosterLink { get; set; }

        [Display(Name = "Afiş dosyası (.jpg, .jpeg, .png, .webp · en fazla 2 MB)")]
        public IFormFile? PosterFile { get; set; }

        [Display(Name = "Mevcut afişi kaldır")]
        public bool RemovePoster { get; set; }

        [Required(ErrorMessage = "Yönetmen seçiniz.")]
        [Display(Name = "Yönetmen")]
        public int? DirectorId { get; set; }

        [Display(Name = "Türler")]
        public List<int> SelectedGenreIds { get; set; } = new();

        /// <summary>TMDB film kimliği (TMDB'den eklenen filmlerde dolu gelir; elle de girilebilir).</summary>
        [Range(1, int.MaxValue, ErrorMessage = "TMDB kimliği pozitif bir sayı olmalıdır.")]
        [Display(Name = "TMDB kimliği")]
        public int? TmdbId { get; set; }

        /// <summary>
        /// TMDB'den doldurulan formda yönetmen listede yoksa önerilen ad. Kaydederken yönetmen seçilmemişse
        /// bu adla yönetmen bulunur ya da yeni yönetmen kaydı oluşturulur.
        /// </summary>
        [StringLength(100, ErrorMessage = "Yönetmen adı en fazla 100 karakter olabilir.")]
        [Display(Name = "Yeni yönetmen adı")]
        public string? NewDirectorName { get; set; }

        public List<Director> Directors { get; set; } = new();
        public List<Genre> Genres { get; set; } = new();
    }

    /// <summary>Film silme onay ekranı: silinecek ilişkili kayıt sayıları.</summary>
    public class FilmDeleteViewModel
    {
        public Film Film { get; set; } = new();
        public int LogCount { get; set; }
        public int WatchlistCount { get; set; }
        public int LikeCount { get; set; }
        public int ListItemCount { get; set; }
    }

    /// <summary>Admin film detayı: film + istatistik + son loglar.</summary>
    public class AdminFilmDetailViewModel
    {
        public Film Film { get; set; } = new();
        public FilmDeleteViewModel Related { get; set; } = new();
        public decimal? AvgRating { get; set; }
        public List<DiaryLog> RecentLogs { get; set; } = new();
    }
}

namespace Cinechive.ViewModels
{
    /// <summary>
    /// _FilmPoster partial'ının modeli. PosterUrl doluysa resim, boşsa veya resim yüklenemezse CSS afiş kutusu gösterilir.
    /// Size: "sm" (tablo küçük önizleme), "md" (kart ızgarası), "lg" (detay sayfası).
    /// </summary>
    public record FilmPosterModel(string Title, int Year, string? PosterUrl, string Size = "md");
}

namespace Cinechive.ViewModels
{
    /// <summary>Admin "TMDB'den film ekle" arama sonucu satırı. ExistingFilmId doluysa film sitede zaten var.</summary>
    public record TmdbImportItem(Cinechive.Services.TmdbMovie Movie, int? ExistingFilmId);

    public class TmdbImportViewModel
    {
        public string Query { get; set; } = string.Empty;
        public bool IsConfigured { get; set; }
        public string? Error { get; set; }
        public List<TmdbImportItem> Results { get; set; } = new();
    }
}
