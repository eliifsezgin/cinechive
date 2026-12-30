using Cinechive.Data;

namespace Cinechive.Services
{
    /// <summary>Toplu TMDB eşleştirme sonucu.</summary>
    public record TmdbMatchSummary(int Total, int Matched, IReadOnlyList<string> Failures, string? Fatal);

    /// <summary>
    /// TMDB kimliği boş olan filmleri TMDB'de arar ve SIKI kuralla eşleştirir:
    /// başlık (Türkçe veya orijinal) normalleştirilmiş hâliyle aynı VE yıl birebir aynı olmalı.
    /// Birden fazla aday varsa en çok oy alan seçilir. Emin olunamayan film boş bırakılır (tahmin yapılmaz).
    /// </summary>
    public class TmdbMatchService
    {
        private const int DelayBetweenRequestsMs = 250;
        private static readonly SemaphoreSlim RunGate = new(1, 1);

        private readonly FilmRepository _films;
        private readonly TmdbClient _tmdb;

        public TmdbMatchService(FilmRepository films, TmdbClient tmdb)
        {
            _films = films;
            _tmdb = tmdb;
        }

        /// <summary>Başka bir eşleştirme sürüyorsa null döner.</summary>
        public async Task<TmdbMatchSummary?> RunAsync(CancellationToken ct)
        {
            if (!await RunGate.WaitAsync(0, ct))
            {
                return null;
            }
            try
            {
                var targets = await _films.GetFilmsWithoutTmdbIdAsync();
                int matched = 0;
                var failures = new List<string>();
                foreach (var film in targets)
                {
                    var queries = new[] { film.OriginalTitle, film.Title }
                        .Where(q => !string.IsNullOrWhiteSpace(q))
                        .Select(q => q!.Trim())
                        .Distinct(StringComparer.OrdinalIgnoreCase);
                    var movies = new Dictionary<int, TmdbMovie>();
                    foreach (string query in queries)
                    {
                        await Task.Delay(DelayBetweenRequestsMs, ct);
                        var (result, found) = await _tmdb.SearchMoviesAsync(query, ct);
                        if (!result.Ok)
                        {
                            if (result.IsFatal)
                            {
                                return new TmdbMatchSummary(targets.Count, matched, failures, result.Message);
                            }
                            failures.Add($"{film.Title} ({film.ReleaseYear}): {result.Message}");
                            continue;
                        }
                        foreach (var m in found) movies.TryAdd(m.Id, m);
                    }

                    var wanted = new[] { film.Title, film.OriginalTitle }
                        .Select(TmdbClient.NormalizeTitle).Where(s => s.Length > 0).ToHashSet();
                    var chosen = movies.Values
                        .Where(m => m.Year == film.ReleaseYear
                                 && (wanted.Contains(TmdbClient.NormalizeTitle(m.Title)) || wanted.Contains(TmdbClient.NormalizeTitle(m.OriginalTitle))))
                        .OrderByDescending(m => m.VoteCount)
                        .FirstOrDefault();
                    if (chosen == null)
                    {
                        failures.Add($"{film.Title} ({film.ReleaseYear}): kesin eşleşme bulunamadı.");
                        continue;
                    }
                    if (await _films.SetTmdbIdAsync(film.FilmId, chosen.Id) > 0)
                    {
                        matched++;
                    }
                    else
                    {
                        failures.Add($"{film.Title} ({film.ReleaseYear}): TMDB kimliği {chosen.Id} başka bir filme atanmış.");
                    }
                }
                return new TmdbMatchSummary(targets.Count, matched, failures, null);
            }
            finally
            {
                RunGate.Release();
            }
        }
    }
}
