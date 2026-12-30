namespace Cinechive.Models
{
    /// <summary>DiaryLogs tablosu: kullanıcının bir filmi izleme kaydı.</summary>
    public class DiaryLog
    {
        public int LogId { get; set; }
        public int UserId { get; set; }
        public string Username { get; set; } = string.Empty;
        public int FilmId { get; set; }
        public string FilmTitle { get; set; } = string.Empty;
        public int ReleaseYear { get; set; }
        public string? PosterUrl { get; set; }
        public DateTime WatchedDate { get; set; }
        public decimal Rating { get; set; }
        public string? ReviewText { get; set; }
        public bool IsRewatch { get; set; }
        public bool ContainsSpoiler { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime? UpdatedAt { get; set; }

        // Sosyal sayaçlar (yalnızca akış ve log detayında doldurulur)
        public int LikeCount { get; set; }
        public int CommentCount { get; set; }
    }
}
