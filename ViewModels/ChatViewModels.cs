namespace Cinechive.ViewModels
{
    /// <summary>Mesaj gönderme sonucu.</summary>
    public enum ChatSendResult { Ok = 0, Locked = 1, Duplicate = 2, TooFast = 3 }

    public class ChatMessage
    {
        public int MessageId { get; set; }
        public int UserId { get; set; }
        public string Username { get; set; } = string.Empty;
        public string FullName { get; set; } = string.Empty;
        public string Text { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; }
        /// <summary>Yazarın bu filme verdiği son puan.</summary>
        public decimal? AuthorRating { get; set; }
        public int? ReplyToId { get; set; }
        /// <summary>Yanıtlanan mesaj silinmişse null.</summary>
        public string? ReplyUsername { get; set; }
        public string? ReplyText { get; set; }
        public bool IsMine { get; set; }
        public bool CanDelete { get; set; }
        public bool CanReply { get; set; }
    }

    /// <summary>Herkese gösterilebilen, spoiler içermeyen oda bilgisi.</summary>
    public class ChatRoom
    {
        public int FilmId { get; set; }
        public string Title { get; set; } = string.Empty;
        public int ReleaseYear { get; set; }
        public string? PosterUrl { get; set; }
        public int MessageCount { get; set; }
        public int PeopleCount { get; set; }
        public DateTime? LastAt { get; set; }
        /// <summary>Kullanıcı filmi loglamış mı?</summary>
        public bool HasWatched { get; set; }
    }

    public class ChatViewModel
    {
        public ChatRoom Room { get; set; } = new();
        /// <summary>Kilitliyse boştur; mesajlar veritabanından hiç okunmaz.</summary>
        public List<ChatMessage> Messages { get; set; } = new();
        public bool IsUnlocked { get; set; }
        public bool HasOlder { get; set; }
        /// <summary>Eski mesajlara bakılıyor; canlı yenileme kapalıdır.</summary>
        public bool IsHistory { get; set; }
        /// <summary>Filmi izlememiş yönetici denetim için okuyor; yazamaz.</summary>
        public bool IsModerating { get; set; }
    }
}
