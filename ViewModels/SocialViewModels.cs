using System.ComponentModel.DataAnnotations;
using Cinechive.Models;

namespace Cinechive.ViewModels
{
    /// <summary>Takipçi / takip edilen listesindeki bir kullanıcı.</summary>
    public class FollowUserItem
    {
        public int UserId { get; set; }
        public string Username { get; set; } = string.Empty;
        public string FullName { get; set; } = string.Empty;
        public string? AvatarUrl { get; set; }
        public DateTime FollowedAt { get; set; }
        public int LogCount { get; set; }
    }

    /// <summary>Akış sayfası: takip edilenlerin logları + takip önerileri.</summary>
    public class FeedViewModel
    {
        public PagedResult<DiaryLog> Feed { get; set; } = new();
        public List<FollowUserItem> Suggestions { get; set; } = new();
        public int FollowingCount { get; set; }
    }

    /// <summary>Log detay sayfası: log, beğeni durumu, yorumlar ve yorum formu.</summary>
    public class LogDetailViewModel
    {
        public DiaryLog Log { get; set; } = new();
        public bool IsLiked { get; set; }
        public bool IsOwner { get; set; }
        public List<LogComment> Comments { get; set; } = new();
        public CommentInput NewComment { get; set; } = new();
    }

    public class CommentInput
    {
        [Required(ErrorMessage = "Yorum boş olamaz.")]
        [StringLength(500, ErrorMessage = "Yorum en fazla 500 karakter olabilir.")]
        [Display(Name = "Yorum")]
        public string? Text { get; set; }
    }

    /// <summary>/u/{username}/takipciler ve /takip-edilenler sayfaları.</summary>
    public class FollowListViewModel
    {
        public User User { get; set; } = new();
        public bool ShowFollowers { get; set; }
        public List<FollowUserItem> Users { get; set; } = new();
    }
}
