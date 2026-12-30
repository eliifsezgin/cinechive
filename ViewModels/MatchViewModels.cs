namespace Cinechive.ViewModels
{
    /// <summary>İki kullanıcının da logladığı film; puanlar o kullanıcının o filme verdiği puanların ortalamasıdır.</summary>
    public class CommonFilm
    {
        public int FilmId { get; set; }
        public string Title { get; set; } = string.Empty;
        public int ReleaseYear { get; set; }
        public string? PosterUrl { get; set; }
        public decimal MyRating { get; set; }
        public decimal TheirRating { get; set; }
        public decimal Diff => Math.Abs(MyRating - TheirRating);
    }

    /// <summary>Kısa film kartı (ortak izlenecekler, birlikte izleme önerileri).</summary>
    public class MatchFilm
    {
        public int FilmId { get; set; }
        public string Title { get; set; } = string.Empty;
        public int ReleaseYear { get; set; }
        public int DurationMinutes { get; set; }
        public string? PosterUrl { get; set; }
        public string? GenreNames { get; set; }
        public decimal? AvgRating { get; set; }
        public bool InMyWatchlist { get; set; }
        public bool InTheirWatchlist { get; set; }
    }

    /// <summary>Uyum hesabının sonucu ve nasıl hesaplandığı (sayfada açıklanır).</summary>
    public class Compatibility
    {
        /// <summary>0-100; hesaplanacak veri yoksa null.</summary>
        public int? Percent { get; set; }
        public int? RatingAgreement { get; set; }
        public int? GenreSimilarity { get; set; }
        public int CommonRatedCount { get; set; }
        public string Label => Percent switch
        {
            null => "Henüz hesaplanamadı",
            >= 85 => "Ruh ikizi",
            >= 70 => "Çok uyumlu",
            >= 55 => "Uyumlu",
            >= 40 => "Farklı ama ilginç",
            _ => "Zıt kutuplar"
        };
    }

    public class MatchViewModel
    {
        public string MyUsername { get; set; } = string.Empty;
        public Cinechive.Models.User Other { get; set; } = new();
        public Compatibility Score { get; set; } = new();
        public List<CommonFilm> CommonFilms { get; set; } = new();
        public List<string> SharedGenres { get; set; } = new();
        public List<MatchFilm> SharedWatchlist { get; set; } = new();
        public List<MatchFilm> Suggestions { get; set; } = new();
        public CommonFilm? BiggestAgreement { get; set; }
        public CommonFilm? BiggestDisagreement { get; set; }
        public bool IsFollowing { get; set; }
    }

    /// <summary>Takip edilenler listesinde uyum satırı.</summary>
    public class MatchListItem
    {
        public string Username { get; set; } = string.Empty;
        public string FullName { get; set; } = string.Empty;
        public Compatibility Score { get; set; } = new();
        public int CommonCount { get; set; }
    }
}
