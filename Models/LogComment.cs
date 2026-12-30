namespace Cinechive.Models
{
    /// <summary>LogComments tablosu: bir günlük kaydına yazılan yorum.</summary>
    public class LogComment
    {
        public int CommentId { get; set; }
        public int LogId { get; set; }
        public int UserId { get; set; }
        public string Username { get; set; } = string.Empty;
        public string FullName { get; set; } = string.Empty;
        public string? AvatarUrl { get; set; }
        public string CommentText { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; }
    }
}
