using System.Globalization;

namespace Cinechive.ViewModels
{
    /// <summary>Ruh hâli seçenekleri (LogMemories.Mood).</summary>
    public record Mood(int Id, string Name, string Icon)
    {
        public static readonly IReadOnlyList<Mood> All = new[]
        {
            new Mood(1, "Neşeli", "bi-emoji-smile"),
            new Mood(2, "Sakin", "bi-cup-hot"),
            new Mood(3, "Hüzünlü", "bi-cloud-rain"),
            new Mood(4, "Yorgun", "bi-moon"),
            new Mood(5, "Heyecanlı", "bi-lightning"),
            new Mood(6, "Romantik", "bi-heart"),
            new Mood(7, "Nostaljik", "bi-hourglass-split"),
            new Mood(8, "Stresli", "bi-wind")
        };

        public static Mood? Find(int? id) => All.FirstOrDefault(m => m.Id == id);
    }

    /// <summary>Kaydın özel ayrıntıları.</summary>
    public class LogMemory
    {
        public string? Company { get; set; }
        public string? Place { get; set; }
        public int? Mood { get; set; }
        public string? Note { get; set; }
        public bool IsEmpty => Company == null && Place == null && Mood == null && Note == null;

        public static LogMemory From(string? company, string? place, int? mood, string? note) => new()
        {
            Company = Clean(company), Place = Clean(place), Mood = mood, Note = Clean(note)
        };

        private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    }

    /// <summary>Anı kartı: izleme kaydı + özel ayrıntılar.</summary>
    public class MemoryItem
    {
        public int LogId { get; set; }
        public int FilmId { get; set; }
        public string FilmTitle { get; set; } = string.Empty;
        public int ReleaseYear { get; set; }
        public string? PosterUrl { get; set; }
        public DateTime WatchedDate { get; set; }
        public decimal Rating { get; set; }
        public LogMemory Memory { get; set; } = new();
        /// <summary>Yıl dönümü listesinde: kaç yıl önce.</summary>
        public int YearsAgo { get; set; }
        /// <summary>Yıl dönümüne kalan gün (0 bugün, eksi geçti).</summary>
        public int DayOffset { get; set; }

        /// <summary>"Ayşe, Mehmet" -> iki kişi.</summary>
        public IEnumerable<string> People => (Memory.Company ?? "")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    public record MemoryCount(string Name, int Count);
    public record MoodStat(Mood Mood, int Count, decimal AvgRating);

    public class MemoryFilter
    {
        public string? Kisi { get; set; }
        public string? Yer { get; set; }
        public int? Mood { get; set; }
        public int Page { get; set; } = 1;
        public bool IsActive => !string.IsNullOrWhiteSpace(Kisi) || !string.IsNullOrWhiteSpace(Yer) || Mood.HasValue;
    }

    public class MemoryIndexViewModel
    {
        public static readonly StringComparer Tr = StringComparer.Create(new CultureInfo("tr-TR"), ignoreCase: true);

        public MemoryFilter Filter { get; set; } = new();
        public PagedResult<MemoryItem> Result { get; set; } = new();
        public int TotalCount { get; set; }
        public List<MemoryItem> OnThisDay { get; set; } = new();
        public List<MemoryItem> WithoutMemory { get; set; } = new();
        public List<MemoryCount> People { get; set; } = new();
        public List<MemoryCount> Places { get; set; } = new();
        public List<MoodStat> Moods { get; set; } = new();
    }
}
