using Microsoft.Extensions.Caching.Memory;

namespace Cinechive.Services
{
    /// <summary>Film detay sayfasında gösterilen TMDB ekleri.</summary>
    public record TmdbFilmExtras(IReadOnlyList<TmdbCastMember> Cast, string? TrailerKey);

    /// <summary>
    /// Film detay sayfası için TMDB'den oyuncu ve fragman bilgisini getirir.
    /// Sonuç 12 saat bellekte tutulur (her sayfa açılışında TMDB'ye istek atılmaz).
    /// TMDB kapalıysa veya hata verirse null döner; sayfa bu bölümleri göstermeden çalışmaya devam eder.
    /// </summary>
    public class TmdbFilmInfoService
    {
        private static readonly TimeSpan CacheFor = TimeSpan.FromHours(12);
        private static readonly TimeSpan FailureCacheFor = TimeSpan.FromMinutes(10);

        private readonly TmdbClient _tmdb;
        private readonly IMemoryCache _cache;
        private readonly ILogger<TmdbFilmInfoService> _logger;

        public TmdbFilmInfoService(TmdbClient tmdb, IMemoryCache cache, ILogger<TmdbFilmInfoService> logger)
        {
            _tmdb = tmdb;
            _cache = cache;
            _logger = logger;
        }

        public async Task<TmdbFilmExtras?> GetExtrasAsync(int? tmdbId, CancellationToken ct)
        {
            if (tmdbId is not > 0 || !_tmdb.IsConfigured)
            {
                return null;
            }
            string key = "tmdb-extras-" + tmdbId.Value;
            if (_cache.TryGetValue(key, out TmdbFilmExtras? cached))
            {
                return cached;
            }

            // Sayfa yüklemesini uzatmamak için en fazla 4 saniye beklenir
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(4));
            TmdbFilmExtras? extras = null;
            try
            {
                var (result, details) = await _tmdb.GetMovieDetailsAsync(tmdbId.Value, timeout.Token);
                if (result.Ok && details != null)
                {
                    extras = new TmdbFilmExtras(details.Cast, details.TrailerKey);
                }
                else
                {
                    _logger.LogInformation("TMDB ekleri alınamadı (film {TmdbId}): {Status}", tmdbId, result.Status);
                }
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                _logger.LogInformation("TMDB ekleri zaman aşımı (film {TmdbId})", tmdbId);
            }
            // Başarısız sonuç da kısa süre saklanır: TMDB kapalıyken her istekte 4 sn beklenmez
            _cache.Set(key, extras, extras != null ? CacheFor : FailureCacheFor);
            return extras;
        }
    }
}
