using System.ComponentModel.DataAnnotations;

namespace Cinechive.ViewModels
{
    /// <summary>Seçilen yılın özet sayıları.</summary>
    public class YearSummary
    {
        public int Logs { get; set; }
        public int DistinctFilms { get; set; }
        public int Minutes { get; set; }
        public decimal? AvgRating { get; set; }
        public int Reviews { get; set; }
        public int Rewatches { get; set; }
        public int ActiveDays { get; set; }
        public double Hours => Math.Round(Minutes / 60.0, 1);
    }

    /// <summary>Yönetmen / tür sıralaması satırı.</summary>
    public class RankItem
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public int Count { get; set; }
        public decimal? AvgRating { get; set; }
    }

    /// <summary>Yılın ilk / son / en uzun filmi gibi tek film satırları.</summary>
    public class YearFilmItem
    {
        public int FilmId { get; set; }
        public string Title { get; set; } = string.Empty;
        public int ReleaseYear { get; set; }
        public int DurationMinutes { get; set; }
        public string? PosterUrl { get; set; }
        public DateTime WatchedDate { get; set; }
        public decimal Rating { get; set; }
    }

    /// <summary>Rozet hesaplamasında kullanılan ham sayılar (tek sorguda alt sorgularla).</summary>
    public class BadgeMetrics
    {
        public int Logs { get; set; }
        public int Films { get; set; }
        public int Reviews { get; set; }
        public int Genres { get; set; }
        public int Classics { get; set; }
        public int SameDirectorMax { get; set; }
        public int BusiestMonth { get; set; }
        public int Following { get; set; }
        public int Followers { get; set; }
        public int Lists { get; set; }
        public int LikesReceived { get; set; }
        public int GoalsReached { get; set; }
    }

    /// <summary>Tek rozet: kazanıldı mı, ilerleme (Current / Target).</summary>
    public record Badge(string Key, string Name, string Description, string Icon, string Color, int Current, int Target)
    {
        public bool Earned => Current >= Target;
        public int Percent => Target <= 0 ? 100 : Math.Min(100, Current * 100 / Target);
    }

    /// <summary>Etkileşimli grafik: bir ayın log sayısı, toplam dakikası ve ortalama puanı.</summary>
    public record ChartMonth(int Logs, int Minutes, decimal? AvgRating);

    /// <summary>Yıllık hedef formu.</summary>
    public class GoalInput
    {
        [Required(ErrorMessage = "Hedef sayısı zorunludur.")]
        [Range(1, 1000, ErrorMessage = "Hedef 1 ile 1000 arasında olmalıdır.")]
        [Display(Name = "Bu yıl kaç film izlemek istiyorsun?")]
        public int? TargetCount { get; set; }
    }

    /// <summary>Yıl sonu özet kartları: istatistik verisi + sinema kişiliği.</summary>
    public class WrappedViewModel
    {
        public InsightsViewModel Data { get; set; } = new();
        public string Username { get; set; } = string.Empty;
        public string PersonaName { get; set; } = string.Empty;
        public string PersonaText { get; set; } = string.Empty;
        public string RaterStyle { get; set; } = string.Empty;
        public string RaterText { get; set; } = string.Empty;
    }

    /// <summary>"İstatistiklerim" sayfası.</summary>
    public class InsightsViewModel
    {
        public int Year { get; set; }
        public List<int> Years { get; set; } = new();
        public YearSummary Summary { get; set; } = new();
        /// <summary>12 eleman: Ocak..Aralık log sayıları.</summary>
        public int[] Monthly { get; set; } = new int[12];
        public List<RankItem> TopGenres { get; set; } = new();
        public List<RankItem> TopDirectors { get; set; } = new();
        public List<YearFilmItem> TopRated { get; set; } = new();
        public YearFilmItem? FirstFilm { get; set; }
        public YearFilmItem? LastFilm { get; set; }
        public YearFilmItem? LongestFilm { get; set; }
        public Dictionary<decimal, int> RatingDistribution { get; set; } = new();
        public int? GoalTarget { get; set; }
        public bool IsCurrentYear { get; set; }
        public GoalInput Goal { get; set; } = new();
        // Tüm zamanlar (seçili yıldan bağımsız)
        public UserStats AllTime { get; set; } = new();
        public List<FilmStatItem> AllTimeTopRated { get; set; } = new();
        public List<GenreCount> AllTimeGenres { get; set; } = new();
        public List<Badge> Badges { get; set; } = new();
    }
}
