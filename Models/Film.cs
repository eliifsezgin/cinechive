namespace Cinechive.Models
{
    /// <summary>Films tablosu + yönetmen adı ve türler.</summary>
    public class Film
    {
        public int FilmId { get; set; }
        public string Title { get; set; } = string.Empty;
        public string? OriginalTitle { get; set; }
        public int ReleaseYear { get; set; }
        public int DurationMinutes { get; set; }
        public string? Synopsis { get; set; }
        public string? PosterUrl { get; set; }
        public int DirectorId { get; set; }
        public string DirectorName { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; }
        /// <summary>TMDB film kimliği (oyuncular/fragman için). Boş olabilir.</summary>
        public int? TmdbId { get; set; }
        public List<Genre> Genres { get; set; } = new();
    }
}
