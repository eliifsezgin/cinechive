namespace Cinechive.ViewModels
{
    /// <summary>
    /// "Bu akşam ne izlesem?" cevapları. Değerler query string'den gelir ve controller'da
    /// BEYAZ LİSTE ile eşlenir; listede olmayan değer "fark etmez" sayılır.
    /// </summary>
    public class TonightInput
    {
        public string? Mood { get; set; }
        public string? Length { get; set; }
        public string? Era { get; set; }
        public string? Source { get; set; }
        /// <summary>"Başka öner" ile daha önce gösterilen filmler (virgülle ayrılmış kimlikler).</summary>
        public string? Skip { get; set; }
        /// <summary>Form gönderildi mi (ilk açılışta yalnızca sorular gösterilir).</summary>
        public bool Go { get; set; }
    }

    /// <summary>Sorgunun SQL parametrelerine dönüşmüş, doğrulanmış hâli.</summary>
    public class TonightCriteria
    {
        public int? UserId { get; set; }
        public int MinDuration { get; set; } = 1;
        public int MaxDuration { get; set; } = 600;
        public int MinYear { get; set; } = 1888;
        public int MaxYear { get; set; } = 2100;
        public List<int> GenreIds { get; set; } = new();
        public bool OnlyWatchlist { get; set; }
        public bool IncludeWatched { get; set; }
        public List<int> Skip { get; set; } = new();
    }

    public class TonightCandidate
    {
        public int FilmId { get; set; }
        public string Title { get; set; } = string.Empty;
        public string? OriginalTitle { get; set; }
        public int ReleaseYear { get; set; }
        public int DurationMinutes { get; set; }
        public string? Synopsis { get; set; }
        public string? PosterUrl { get; set; }
        public string DirectorName { get; set; } = string.Empty;
        public string? GenreNames { get; set; }
        public decimal? AvgRating { get; set; }
        public int LogCount { get; set; }
        public bool InWatchlist { get; set; }
        public bool Watched { get; set; }
        public int FavGenreHits { get; set; }
        /// <summary>"Neden bu film?" maddeleri (C#'ta üretilir).</summary>
        public List<string> Reasons { get; set; } = new();
    }

    /// <summary>Sihirbazdaki seçenek: değer (query string), etiket, ikon.</summary>
    public record TonightOption(string Value, string Label, string Icon);

    public class TonightViewModel
    {
        public TonightInput Input { get; set; } = new();
        public TonightCandidate? Pick { get; set; }
        public List<TonightCandidate> Alternatives { get; set; } = new();
        public bool IsAuthenticated { get; set; }
        public List<string> FavoriteGenres { get; set; } = new();
        public IReadOnlyList<TonightOption> Moods { get; set; } = Array.Empty<TonightOption>();
        public IReadOnlyList<TonightOption> Lengths { get; set; } = Array.Empty<TonightOption>();
        public IReadOnlyList<TonightOption> Eras { get; set; } = Array.Empty<TonightOption>();
        public IReadOnlyList<TonightOption> Sources { get; set; } = Array.Empty<TonightOption>();
    }
}
