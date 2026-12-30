namespace Cinechive.ViewModels
{
    /// <summary>Bildirim listesindeki tek satır. Type: 1 takip, 2 log beğenisi, 3 yorum, 4 gece daveti, 5 kazanan film, 6 gece iptali, 7 davetli katıldı, 8 sohbet yanıtı.</summary>
    public class NotificationItem
    {
        public int NotificationId { get; set; }
        public int Type { get; set; }
        public int? LogId { get; set; }
        public bool IsRead { get; set; }
        public DateTime CreatedAt { get; set; }
        public string ActorUsername { get; set; } = string.Empty;
        public string ActorFullName { get; set; } = string.Empty;
        public string? ActorAvatarUrl { get; set; }
        public string? FilmTitle { get; set; }
        public string? CommentText { get; set; }
        public int? PartyId { get; set; }
        public string? PartyTitle { get; set; }
        public int? MessageId { get; set; }
        public int? ChatFilmId { get; set; }
        /// <summary>Takip bildiriminde: alıcı da bu kişiyi takip ediyor mu?</summary>
        public bool FollowsBack { get; set; }
    }

    public class NotificationsViewModel
    {
        public PagedResult<NotificationItem> Result { get; set; } = new();
        public int UnreadCount { get; set; }
    }
}
