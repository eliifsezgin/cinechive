namespace Cinechive.Models
{
    /// <summary>UserLists tablosu (Öncelik 2): kullanıcının özel film listesi.</summary>
    public class UserList
    {
        public int ListId { get; set; }
        public int UserId { get; set; }
        public string OwnerUsername { get; set; } = string.Empty;
        public string ListName { get; set; } = string.Empty;
        public string? Description { get; set; }
        public bool IsPublic { get; set; }
        public DateTime CreatedAt { get; set; }
        public int ItemCount { get; set; }
    }

    /// <summary>ListItems tablosu satırı + film bilgisi.</summary>
    public class ListItem
    {
        public int ListId { get; set; }
        public int FilmId { get; set; }
        public string Title { get; set; } = string.Empty;
        public int ReleaseYear { get; set; }
        public string? PosterUrl { get; set; }
        public string DirectorName { get; set; } = string.Empty;
        public int Position { get; set; }
    }
}
