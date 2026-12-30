using Cinechive.Models;

namespace Cinechive.ViewModels
{
    /// <summary>Kullanıcının kişisel istatistikleri.</summary>
    public class UserStats
    {
        public int TotalLogs { get; set; }
        public int DistinctFilms { get; set; }
        public int ThisYear { get; set; }
        public decimal? AvgRating { get; set; }
        public int TotalMinutes { get; set; }
        public int WatchlistCount { get; set; }
        public int LikeCount { get; set; }
        public int ListCount { get; set; }
        public double TotalHours => Math.Round(TotalMinutes / 60.0, 1);
    }

    public class GenreCount
    {
        public string GenreName { get; set; } = string.Empty;
        public int Count { get; set; }
    }

    /// <summary>Film bazlı istatistik satırı (en çok loglanan, en yüksek puanlı...).</summary>
    public class FilmStatItem
    {
        public int FilmId { get; set; }
        public string Title { get; set; } = string.Empty;
        public int ReleaseYear { get; set; }
        public int LogCount { get; set; }
        public decimal? AvgRating { get; set; }
        public string? PosterUrl { get; set; }
    }

    public class MonthCount
    {
        public string Label { get; set; } = string.Empty;
        public int Count { get; set; }
    }

    /// <summary>Giriş yapan üyenin ana sayfası.</summary>
    public class MemberHomeViewModel
    {
        public string FirstName { get; set; } = string.Empty;
        public UserStats Stats { get; set; } = new();
        public List<MemoryItem> OnThisDay { get; set; } = new();
        public List<PartyListItem> Parties { get; set; } = new();
        public List<TonightCandidate> Picks { get; set; } = new();
        public List<DiaryLog> Feed { get; set; } = new();
        public List<UserList> PublicLists { get; set; } = new();
    }

    public class AdminDashboardViewModel
    {
        public int TotalUsers { get; set; }
        public int ActiveUsers { get; set; }
        public int PassiveUsers { get; set; }
        public int AdminCount { get; set; }
        public int TotalFilms { get; set; }
        public int TotalDirectors { get; set; }
        public int TotalGenres { get; set; }
        public int TotalLogs { get; set; }
        public int TodayLogs { get; set; }
        public int MonthLogs { get; set; }
        public int TotalReviews { get; set; }
        public decimal? SiteAvgRating { get; set; }
        public List<FilmStatItem> TopLogged { get; set; } = new();
        public List<FilmStatItem> TopRated { get; set; } = new();
        public List<User> RecentUsers { get; set; } = new();
        public List<MonthCount> MonthlyLogs { get; set; } = new();
    }

    /// <summary>Herkese açık profil sayfası (Öncelik 2).</summary>
    public class MemberProfileViewModel
    {
        public User User { get; set; } = new();
        public UserStats Stats { get; set; } = new();
        public List<DiaryLog> RecentLogs { get; set; } = new();
        public List<UserList> PublicLists { get; set; } = new();
        public List<FilmShortItem> LikedFilms { get; set; } = new();
        public bool IsOwnProfile { get; set; }
        public int FollowerCount { get; set; }
        public int FollowingCount { get; set; }
        public bool IsFollowing { get; set; }
        /// <summary>Kazanılmış rozetler (profilde gösterilir).</summary>
        public List<Badge> Badges { get; set; } = new();
    }
}
