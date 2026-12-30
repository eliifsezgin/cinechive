using System.Diagnostics;
using Cinechive.Data;
using Cinechive.ViewModels;
using Microsoft.Data.SqlClient;

namespace Cinechive.Services
{
    /// <summary>
    /// "Afişleri TMDB'den getir" toplu işlemi.
    ///
    /// Hangi filmler işlenir?
    /// - Eksikler (varsayılan): PosterUrl boş VEYA "/posters/..." olup dosya wwwroot/posters içinde YOKSA
    ///   (ya da yol güvenli kalıba uymuyorsa). Geçersiz/başka biçimdeki değerler de eksik sayılır.
    /// - Tümünü yeniden getir: yukarıdakiler + dosyası mevcut yerel afişler.
    /// - "https://" ile başlayan dış afişlere HİÇBİR modda dokunulmaz.
    ///
    /// Eşleştirme (yanlış afişi azaltmak için sıkı):
    /// - TMDB'de OriginalTitle ve Title ile ayrı ayrı aranır, sonuçlar birleştirilir.
    /// - Yalnızca yayın yılı BİREBİR aynı olan VE başlığı (TMDB title veya original_title) bizim Title veya
    ///   OriginalTitle'ımızla normalleştirilmiş hâliyle eşleşen ve afişi olan sonuç kabul edilir.
    /// - Birden fazla aday varsa oy sayısı (vote_count) en yüksek olan seçilir.
    ///
    /// Bulunamayan filmde PosterUrl boş bırakılır (kırık yerel yol temizlenir) ki CSS kutusu görünsün.
    /// "Tümünü yeniden getir"de bulunamayan bir filmin diskte duran afişi korunur.
    /// </summary>
    public class PosterFetchService
    {
        private const int DelayBetweenRequestsMs = 300;           // TMDB'yi yormamak için istekler arası kısa bekleme
        private static readonly SemaphoreSlim RunGate = new(1, 1); // aynı anda tek toplu işlem

        private readonly FilmRepository _films;
        private readonly TmdbClient _tmdb;
        private readonly PosterStorage _posters;
        private readonly ILogger<PosterFetchService> _logger;
        private bool _firstRequest = true;

        public PosterFetchService(FilmRepository films, TmdbClient tmdb, PosterStorage posters, ILogger<PosterFetchService> logger)
        {
            _films = films;
            _tmdb = tmdb;
            _posters = posters;
            _logger = logger;
        }

        /// <summary>Toplu işlemi çalıştırır. Başka bir işlem sürüyorsa null döner.</summary>
        public async Task<PosterFetchSummary?> RunAsync(bool refreshAll, CancellationToken ct)
        {
            if (!await RunGate.WaitAsync(0, ct))
            {
                return null;
            }
            var watch = Stopwatch.StartNew();
            var summary = new PosterFetchSummary { RefreshAll = refreshAll };
            try
            {
                var targets = await _films.GetPosterTargetsAsync();
                summary.TotalFilms = targets.Count;

                if (!_tmdb.IsConfigured)
                {
                    summary.AbortReason = "TMDB anahtarı tanımlı değil. User Secrets'a \"Tmdb:ApiKey\" ekleyip uygulamayı yeniden başlatın.";
                    return summary;
                }

                foreach (var film in targets)
                {
                    string? current = film.PosterUrl?.Trim();
                    bool isExternal = current != null && current.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
                    bool localFileOk = _posters.LocalFileExists(current);

                    if (isExternal)
                    {
                        summary.SkippedExternal++;
                        continue;
                    }
                    if (localFileOk && !refreshAll)
                    {
                        summary.SkippedExisting++;
                        continue;
                    }

                    summary.Processed++;
                    var outcome = await ProcessFilmAsync(film, current, localFileOk, ct);
                    if (outcome.Success != null)
                    {
                        summary.Successes.Add(outcome.Success);
                    }
                    if (outcome.Failure != null)
                    {
                        summary.Failures.Add(outcome.Failure);
                    }
                    if (outcome.Fatal != null)
                    {
                        summary.AbortReason = outcome.Fatal;
                        break;
                    }
                }
                _logger.LogInformation("TMDB toplu afiş: işlenen {Processed}, indirilen {Downloaded}, bulunamayan {Failed}, durdurma: {Aborted}",
                    summary.Processed, summary.Downloaded, summary.Failures.Count, summary.AbortReason != null);
                return summary;
            }
            finally
            {
                summary.Duration = watch.Elapsed;
                RunGate.Release();
            }
        }

        private record Outcome(PosterFetchSuccess? Success, PosterFetchFailure? Failure, string? Fatal);

        private async Task<Outcome> ProcessFilmAsync(PosterTarget film, string? current, bool localFileOk, CancellationToken ct)
        {
            // 1) Arama: önce orijinal ad, sonra Türkçe ad (aynıysa tek arama)
            var queries = new[] { film.OriginalTitle, film.Title }
                .Where(q => !string.IsNullOrWhiteSpace(q))
                .Select(q => q!.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            var movies = new Dictionary<int, TmdbMovie>();
            foreach (string query in queries)
            {
                await PauseAsync(ct);
                var (result, found) = await _tmdb.SearchMoviesAsync(query, ct);
                if (!result.Ok)
                {
                    return await FailAsync(film, current, localFileOk, result.Message, result.IsFatal ? result.Message : null);
                }
                foreach (var m in found)
                {
                    movies.TryAdd(m.Id, m);
                }
            }

            // 2) Sıkı eşleştirme: yıl birebir + başlık eşleşmesi + afiş var; birden fazlaysa en çok oy alan
            var wanted = new[] { film.Title, film.OriginalTitle }
                .Select(TmdbClient.NormalizeTitle)
                .Where(s => s.Length > 0)
                .ToHashSet();
            bool TitleMatches(TmdbMovie m) =>
                wanted.Contains(TmdbClient.NormalizeTitle(m.Title)) || wanted.Contains(TmdbClient.NormalizeTitle(m.OriginalTitle));

            var titleMatches = movies.Values.Where(TitleMatches).ToList();
            var exact = titleMatches.Where(m => m.Year == film.ReleaseYear).ToList();
            var withPoster = exact.Where(m => m.PosterPath != null).OrderByDescending(m => m.VoteCount).ToList();

            if (withPoster.Count == 0)
            {
                string reason = movies.Count == 0 ? "TMDB'de sonuç bulunamadı."
                    : titleMatches.Count == 0 ? "Başlık eşleşmedi (TMDB'deki ilk sonuçlar: " + string.Join(", ", movies.Values.Take(3).Select(m => $"{m.Title} ({m.Year?.ToString() ?? "?"})")) + ")."
                    : exact.Count == 0 ? "Yıl eşleşmedi (TMDB'deki yıl: " + string.Join(", ", titleMatches.Select(m => m.Year?.ToString() ?? "?").Distinct()) + ")."
                    : "TMDB'de bu filmin afişi yok.";
                return await FailAsync(film, current, localFileOk, reason, null);
            }
            var chosen = withPoster[0];

            // 3) İndirme (yalnızca image.tmdb.org, en fazla 2 MB, imza kontrolü)
            await PauseAsync(ct);
            var (download, data) = await _tmdb.DownloadPosterAsync(chosen.PosterPath!, ct);
            if (!download.Ok || data == null)
            {
                return await FailAsync(film, current, localFileOk, download.Message, download.IsFatal ? download.Message : null);
            }

            // 4) GUID adıyla kaydet, veri tabanını güncelle, eski yerel dosyayı (başka film kullanmıyorsa) sil
            string newUrl = await _posters.SaveBytesAsync(data, ct);
            try
            {
                await _films.UpdatePosterUrlAsync(film.FilmId, newUrl);
            }
            catch (SqlException ex)
            {
                _posters.DeleteIfLocal(newUrl);
                return new Outcome(null, new PosterFetchFailure(film.FilmId, film.Title, film.ReleaseYear, "Veri tabanı hatası: " + SqlHelper.ToUserMessage(ex)), null);
            }
            await DeleteOldLocalAsync(current, film.FilmId);
            return new Outcome(new PosterFetchSuccess(film.FilmId, film.Title, film.ReleaseYear, newUrl,
                $"{chosen.Title} ({chosen.Year}) · {chosen.VoteCount} oy"), null, null);
        }

        /// <summary>
        /// Bulunamadı/hata: afişi diskte duran filmde afiş korunur; boş, kırık veya geçersiz yolda PosterUrl NULL yapılır.
        /// İşlem durduran (fatal) hatalarda veriye dokunulmaz.
        /// </summary>
        private async Task<Outcome> FailAsync(PosterTarget film, string? current, bool localFileOk, string reason, string? fatal)
        {
            if (fatal == null && !localFileOk && !string.IsNullOrEmpty(current))
            {
                await _films.UpdatePosterUrlAsync(film.FilmId, null);
                reason += " Kırık afiş yolu temizlendi.";
            }
            else if (fatal == null && localFileOk)
            {
                reason += " Mevcut afiş korundu.";
            }
            return new Outcome(null, new PosterFetchFailure(film.FilmId, film.Title, film.ReleaseYear, reason), fatal);
        }

        private async Task DeleteOldLocalAsync(string? oldUrl, int filmId)
        {
            if (PosterStorage.TryGetLocalFileName(oldUrl, out _)
                && await _films.CountOtherFilmsWithPosterAsync(oldUrl!, filmId) == 0)
            {
                _posters.DeleteIfLocal(oldUrl);   // yalnızca wwwroot/posters içi, yol doğrulamalı
            }
        }

        private async Task PauseAsync(CancellationToken ct)
        {
            if (_firstRequest)
            {
                _firstRequest = false;
                return;
            }
            await Task.Delay(DelayBetweenRequestsMs, ct);
        }
    }
}
