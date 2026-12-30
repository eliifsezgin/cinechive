namespace Cinechive.ViewModels
{
    public class SearchFilm
    {
        public int FilmId { get; set; }
        public string Title { get; set; } = string.Empty;
        public string? OriginalTitle { get; set; }
        public int ReleaseYear { get; set; }
        public string? PosterUrl { get; set; }
        public string DirectorName { get; set; } = string.Empty;
        public string? GenreNames { get; set; }
        public decimal? AvgRating { get; set; }
        public int LogCount { get; set; }
    }

    public class SearchDirector
    {
        public int DirectorId { get; set; }
        public string FullName { get; set; } = string.Empty;
        public string? Country { get; set; }
        public int FilmCount { get; set; }
    }

    public class SearchMember
    {
        public string Username { get; set; } = string.Empty;
        public string FullName { get; set; } = string.Empty;
        public int LogCount { get; set; }
    }

    public class SearchGenre
    {
        public int GenreId { get; set; }
        public string Name { get; set; } = string.Empty;
        public int FilmCount { get; set; }
    }

    /// <summary>Birleşik arama sonucu (filmler, yönetmenler, üyeler, türler).</summary>
    public class SearchViewModel
    {
        public string Query { get; set; } = string.Empty;
        public List<string> Tokens { get; set; } = new();
        public List<SearchFilm> Films { get; set; } = new();
        public List<SearchDirector> Directors { get; set; } = new();
        public List<SearchMember> Members { get; set; } = new();
        public List<SearchGenre> Genres { get; set; } = new();
        public bool TooShort { get; set; }
        public int Total => Films.Count + Directors.Count + Members.Count + Genres.Count;
    }
}
