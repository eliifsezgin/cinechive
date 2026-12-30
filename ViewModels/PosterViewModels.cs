namespace Cinechive.ViewModels
{
    /// <summary>Toplu afiş getirmede işlenecek filmin bilgileri.</summary>
    public record PosterTarget(int FilmId, string Title, string? OriginalTitle, int ReleaseYear, string? PosterUrl);

    /// <summary>Bulunamayan / işlenemeyen bir film ve nedeni.</summary>
    public record PosterFetchFailure(int FilmId, string Title, int Year, string Reason);

    /// <summary>Afişi başarıyla indirilen film.</summary>
    public record PosterFetchSuccess(int FilmId, string Title, int Year, string PosterUrl, string TmdbTitle);

    /// <summary>"Afişleri TMDB'den getir" işleminin özeti (özet sayfasında gösterilir).</summary>
    public class PosterFetchSummary
    {
        /// <summary>true: "Tümünü yeniden getir"; false: yalnızca eksik/kırık afişler.</summary>
        public bool RefreshAll { get; set; }
        public int TotalFilms { get; set; }
        /// <summary>Dış https afişi olduğu için dokunulmayan filmler.</summary>
        public int SkippedExternal { get; set; }
        /// <summary>Kurala göre işlenmesi gerekmeyen filmler (dosyası diskte olan yerel afişler).</summary>
        public int SkippedExisting { get; set; }
        public int Processed { get; set; }
        public int Downloaded => Successes.Count;
        public List<PosterFetchSuccess> Successes { get; } = new();
        public List<PosterFetchFailure> Failures { get; } = new();
        /// <summary>İşlem kimlik/ağ hatası yüzünden yarıda kesildiyse sebebi.</summary>
        public string? AbortReason { get; set; }
        public TimeSpan Duration { get; set; }
    }
}
