# Cinechive — TMDB'den Otomatik Afiş Getirme

Bu belge yalnızca bu turdaki değişiklikleri içerir. Afiş özelliğinin tamamı için `AFIS_DESTEGI.md` belgesine bakın.

**Durum:** Kod derlendi (`dotnet build`: 0 hata, 0 uyarı). Toplu işlem, istekleri yakalayıp hazır yanıt veren sahte bir TMDB ile gerçek LocalDB ve gerçek `wwwroot/posters` klasörü üzerinde uçtan uca test edildi. Arayüz tarayıcıda gerçek TMDB sunucusuna karşı denendi. Geçerli bir anahtar olmadığı için gerçek TMDB'den başarılı afiş indirme **denenemedi**; o yolu sizin anahtarınızla F bölümündeki adımlarla doğrulayın.

## Neden "TMDB API anahtarı geçersiz" çıkıyordu?

Önceki sürüm anahtarı her zaman `?api_key=` parametresiyle gönderiyordu. TMDB'nin Settings > API sayfasında iki değer vardır. Uzun **API Read Access Token**'ı (`eyJ...`) bu parametreyle gönderirseniz TMDB 401 döndürür ve eski kod bunu "anahtar geçersiz" diye gösteriyordu. Yeni kod anahtarın biçimine bakıyor: 32 karakterlik **API Key** → `api_key` parametresi, `eyJ` ile başlayan token → `Authorization: Bearer` başlığı. Hata mesajları da artık gerçek sebebi ve kullanılan kimlik *türünü* söylüyor (anahtarın kendisini değil).

> Not: Bu çalışma kopyasında "Afişleri TMDB'den getir" adlı bir toplu düğme yoktu; önceki sürümde yalnızca film formunda tek film için "Afişi TMDB'den bul" vardı. Toplu işlem bu turda istenen kurallarla sıfırdan yazıldı. Kendi kopyanızda başka bir toplu düğme eklediyseniz onu kaldırıp bunu kullanın.

## Neler değişti

| İstek | Karşılığı |
|---|---|
| A — Eksik kriteri | `PosterFetchService`: `PosterUrl` boş **veya** `/posters/...` olup dosya `wwwroot/posters` içinde yok (kalıp + `GetFullPath` doğrulamalı `File.Exists`). Geçersiz biçimli değerler de eksik sayılır. `https://` afişlere dokunulmaz. |
| B — Tümünü yeniden getir | Onay penceresiyle; dosyası duran yerel afişler de yenilenir. Eski dosya yalnızca `wwwroot/posters` içindeyse ve başka film kullanmıyorsa silinir. |
| C — İki kimlik biçimi | `TmdbClient`: `eyJ...` → Bearer başlığı, 32 karakterlik onaltılık → `api_key`, diğer → "biçim tanınmadı". Anahtar loglanmaz ve gösterilmez (`RemoveAllLoggers`). |
| D — Gerçek sebep | Anahtar tanımlı değil / biçim tanınmadı / 401 reddedildi / ağ hatası / zaman aşımı / beklenmeyen HTTP durumu (kodla) / beklenmeyen yanıt. Sunucuda anahtarsız kısa log satırı. |
| E — Bağlantı testi | Admin > Filmler üstünde "TMDB bağlantısını test et" (POST + antiforgery + Admin). `GET /3/authentication` tek istek. |
| F — Özet sayfası | `PosterFetchResult`: toplam, işlenen, indirilen, bulunamayan (başlık, yıl, neden), dokunulmayan, süre. Bulunamayanın afişi boş kalır. |
| G — Doğru eşleşme | Orijinal ad ve Türkçe ad ile ayrı aranır; yalnızca yılı birebir eşleşen ve başlığı (Title/OriginalTitle, normalleştirilmiş) eşleşen, afişi olan sonuç kabul edilir; en çok oy alan seçilir. |
| H — Kısıtlar | Sabit hostlar, 2 MB, imza, GUID, 10 sn zaman aşımı, istekler arası 300 ms, tek seferde tek toplu işlem, User Secrets `Tmdb:ApiKey`. |
| Kaldırılan | `Database/03_poster_paths.sql` ve dosya adı tablosu / elle kopyalama adımları (README, teslim rehberi ve `AFIS_DESTEGI.md` güncellendi). |
| Eski hata düzeltmesi | `_DeleteModal`'a antiforgery token eklendi (onay pencereli tüm işlemler 400 veriyordu). |

---

## A. Yeni ve tamamen değişen dosyalar

| Dosya | Durum |
|---|---|
| `Services/TmdbClient.cs` | **Tamamen değiştirin** (yeniden yazıldı) |
| `Services/PosterFetchService.cs` | Yeni |
| `ViewModels/PosterViewModels.cs` | Yeni |
| `Areas/Admin/Views/Films/PosterFetchResult.cshtml` | Yeni |
| `Database/03_poster_paths.sql` | **Silin** |

### A.1 `Services/TmdbClient.cs`

```csharp
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Cinechive.Services
{
    /// <summary>TMDB isteğinin sonucu. Ok değilse Message kullanıcıya gösterilecek gerçek sebeptir.</summary>
    public enum TmdbStatus { Ok, NotConfigured, BadKeyFormat, Unauthorized, NetworkError, Timeout, UnexpectedStatus, UnexpectedResponse }

    public record TmdbCallResult(TmdbStatus Status, string Message, int? HttpStatusCode = null)
    {
        public bool Ok => Status == TmdbStatus.Ok;

        /// <summary>Kimlik/ağ sorunları: toplu işlemde sonraki filmleri denemenin anlamı yoktur.</summary>
        public bool IsFatal => Status is TmdbStatus.NotConfigured or TmdbStatus.BadKeyFormat or TmdbStatus.Unauthorized
                                         or TmdbStatus.NetworkError or TmdbStatus.Timeout;
    }

    /// <summary>TMDB arama sonucundaki tek bir film.</summary>
    public record TmdbMovie(int Id, string Title, string OriginalTitle, int? Year, string? PosterPath, int VoteCount)
    {
        public string? PosterUrl => PosterPath == null ? null : TmdbClient.ImageBase + "w500" + PosterPath;
        public string? ThumbUrl => PosterPath == null ? null : TmdbClient.ImageBase + "w185" + PosterPath;
    }

    /// <summary>Film formundaki elle seçim için öneri (JSON).</summary>
    public record TmdbPosterOption(string Title, int? Year, string PosterUrl, string ThumbUrl);

    public record TmdbSearchResult(bool Ok, string? Error, IReadOnlyList<TmdbPosterOption> Options);

    /// <summary>
    /// TMDB istemcisi.
    /// - Anahtar "Tmdb:ApiKey" ayarından (User Secrets önerilir) okunur. Biçimi otomatik anlaşılır:
    ///   "eyJ" ile başlayan uzun Read Access Token → "Authorization: Bearer" başlığı;
    ///   32 karakterlik onaltılık API Key → "?api_key=" parametresi.
    /// - Anahtar hiçbir yerde loglanmaz/gösterilmez; bu istemcinin HttpClient logları Program.cs'te kapatılmıştır
    ///   (aksi hâlde istek adresi ve api_key log'a düşebilirdi).
    /// - İstekler YALNIZCA sabit iki adrese gider: api.themoviedb.org (arama/test) ve image.tmdb.org (afiş indirme).
    ///   Kullanıcıdan yalnızca sorgu metni alınır (URL-encode edilir); poster_path kalıpla doğrulanır.
    /// </summary>
    public class TmdbClient
    {
        public const string Attribution = "This product uses the TMDB API but is not endorsed or certified by TMDB.";
        public const string ApiBase = "https://api.themoviedb.org/3/";
        public const string ImageBase = "https://image.tmdb.org/t/p/";

        private static readonly Regex PosterPathPattern = new(@"^/[A-Za-z0-9_-]+\.(jpg|jpeg|png)$", RegexOptions.CultureInvariant);
        private static readonly Regex ApiKeyPattern = new(@"^[0-9a-fA-F]{32}$", RegexOptions.CultureInvariant);

        private enum AuthMode { None, BadFormat, ApiKey, Bearer }

        private readonly HttpClient _http;
        private readonly string? _key;
        private readonly AuthMode _mode;
        private readonly ILogger<TmdbClient> _logger;

        public TmdbClient(HttpClient http, IConfiguration configuration, ILogger<TmdbClient> logger)
        {
            _http = http;
            _http.Timeout = TimeSpan.FromSeconds(10);
            _logger = logger;
            _key = configuration["Tmdb:ApiKey"]?.Trim();
            _mode = string.IsNullOrEmpty(_key) ? AuthMode.None
                  : _key.StartsWith("eyJ", StringComparison.Ordinal) ? AuthMode.Bearer
                  : ApiKeyPattern.IsMatch(_key) ? AuthMode.ApiKey
                  : AuthMode.BadFormat;
        }

        public bool IsConfigured => _mode != AuthMode.None;

        /// <summary>Ekranda gösterilebilecek kimlik türü (anahtarın kendisi DEĞİL).</summary>
        public string AuthDescription => _mode switch
        {
            AuthMode.Bearer => "Read Access Token (Bearer başlığı)",
            AuthMode.ApiKey => "API Key (api_key parametresi)",
            AuthMode.BadFormat => "tanınmayan biçim",
            _ => "tanımlı değil"
        };

        /// <summary>Bağlantı testi: tek hafif istek (GET /authentication).</summary>
        public async Task<TmdbCallResult> TestConnectionAsync(CancellationToken ct)
        {
            var (result, json) = await GetJsonAsync("authentication", "test", ct);
            if (!result.Ok)
            {
                return result;
            }
            using (json)
            {
                bool success = json!.RootElement.TryGetProperty("success", out var s) && s.ValueKind == JsonValueKind.True;
                return success
                    ? new TmdbCallResult(TmdbStatus.Ok, $"TMDB bağlantısı başarılı. Kimlik türü: {AuthDescription}.")
                    : new TmdbCallResult(TmdbStatus.UnexpectedResponse, "TMDB beklenmeyen bir yanıt verdi (success alanı yok).");
            }
        }

        /// <summary>Başlığa göre film arar (yıl filtresi uygulanmaz; eşleştirmeyi çağıran yapar).</summary>
        public async Task<(TmdbCallResult Result, List<TmdbMovie> Movies)> SearchMoviesAsync(string query, CancellationToken ct)
        {
            var movies = new List<TmdbMovie>();
            query = (query ?? string.Empty).Trim();
            if (query.Length == 0 || query.Length > 200)
            {
                return (new TmdbCallResult(TmdbStatus.UnexpectedResponse, "Aranacak film adı boş veya çok uzun."), movies);
            }
            string path = "search/movie?include_adult=false&language=tr-TR&query=" + Uri.EscapeDataString(query);
            var (result, json) = await GetJsonAsync(path, "arama", ct);
            if (!result.Ok)
            {
                return (result, movies);
            }
            using (json)
            {
                if (!json!.RootElement.TryGetProperty("results", out var results) || results.ValueKind != JsonValueKind.Array)
                {
                    return (new TmdbCallResult(TmdbStatus.UnexpectedResponse, "TMDB beklenmeyen bir yanıt verdi (results alanı yok)."), movies);
                }
                foreach (var item in results.EnumerateArray())
                {
                    movies.Add(ParseMovie(item));
                }
            }
            return (result, movies);
        }

        /// <summary>Film formundaki "Afişi TMDB'den bul" için öneriler (yıl eşleşenler önde).</summary>
        public async Task<TmdbSearchResult> SearchPosterOptionsAsync(string title, int? year, CancellationToken ct)
        {
            var (result, movies) = await SearchMoviesAsync(title, ct);
            if (!result.Ok)
            {
                return new TmdbSearchResult(false, result.Message, Array.Empty<TmdbPosterOption>());
            }
            var options = movies
                .Where(m => m.PosterPath != null)
                .OrderByDescending(m => year.HasValue && m.Year == year)
                .ThenByDescending(m => m.VoteCount)
                .Take(8)
                .Select(m => new TmdbPosterOption(m.Title, m.Year, m.PosterUrl!, m.ThumbUrl!))
                .ToList();
            return new TmdbSearchResult(true, null, options);
        }

        /// <summary>
        /// Afişi image.tmdb.org'dan indirir: en fazla 2 MB okunur, içerik imzası kontrol edilir.
        /// Kimlik bilgisi bu isteğe EKLENMEZ (yalnızca API isteklerine eklenir).
        /// </summary>
        public async Task<(TmdbCallResult Result, byte[]? Data)> DownloadPosterAsync(string posterPath, CancellationToken ct)
        {
            if (!PosterPathPattern.IsMatch(posterPath))
            {
                return (new TmdbCallResult(TmdbStatus.UnexpectedResponse, "TMDB afiş yolu beklenmeyen biçimde."), null);
            }
            var uri = new Uri(ImageBase + "w500" + posterPath, UriKind.Absolute);
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, uri);
                using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
                if (!response.IsSuccessStatusCode)
                {
                    int code = (int)response.StatusCode;
                    _logger.LogWarning("TMDB afiş indirme başarısız: HTTP {Status}", code);
                    return (new TmdbCallResult(TmdbStatus.UnexpectedStatus, $"Afiş indirilemedi (HTTP {code}).", code), null);
                }
                if (response.Content.Headers.ContentLength > PosterStorage.MaxFileBytes)
                {
                    return (new TmdbCallResult(TmdbStatus.UnexpectedResponse, "Afiş 2 MB'tan büyük, indirilmedi."), null);
                }
                await using var stream = await response.Content.ReadAsStreamAsync(ct);
                using var buffer = new MemoryStream();
                var chunk = new byte[81920];
                int read;
                while ((read = await stream.ReadAsync(chunk, ct)) > 0)
                {
                    buffer.Write(chunk, 0, read);
                    if (buffer.Length > PosterStorage.MaxFileBytes)
                    {
                        return (new TmdbCallResult(TmdbStatus.UnexpectedResponse, "Afiş 2 MB'tan büyük, indirilmedi."), null);
                    }
                }
                byte[] data = buffer.ToArray();
                if (PosterStorage.DetectImageExtension(data) == null)
                {
                    return (new TmdbCallResult(TmdbStatus.UnexpectedResponse, "İndirilen dosya geçerli bir resim değil (imza kontrolü)."), null);
                }
                return (new TmdbCallResult(TmdbStatus.Ok, "ok"), data);
            }
            catch (Exception ex) when (ex is TaskCanceledException && !ct.IsCancellationRequested)
            {
                _logger.LogWarning("TMDB afiş indirme zaman aşımı.");
                return (new TmdbCallResult(TmdbStatus.Timeout, "Afiş indirilirken zaman aşımı oluştu (10 sn)."), null);
            }
            catch (HttpRequestException ex)
            {
                _logger.LogWarning("TMDB afiş indirme ağ hatası: {Error}", ex.Message);
                return (new TmdbCallResult(TmdbStatus.NetworkError, "Afiş indirilirken ağ hatası oluştu: " + ex.Message), null);
            }
        }

        /// <summary>API isteği: kimliği anahtarın biçimine göre ekler, sonucu gerçek sebebiyle sınıflandırır.</summary>
        private async Task<(TmdbCallResult Result, JsonDocument? Json)> GetJsonAsync(string relativePath, string purpose, CancellationToken ct)
        {
            switch (_mode)
            {
                case AuthMode.None:
                    return (new TmdbCallResult(TmdbStatus.NotConfigured,
                        "TMDB anahtarı tanımlı değil. User Secrets'a \"Tmdb:ApiKey\" ekleyip uygulamayı yeniden başlatın."), null);
                case AuthMode.BadFormat:
                    return (new TmdbCallResult(TmdbStatus.BadKeyFormat,
                        "TMDB anahtarının biçimi tanınmadı: 32 karakterli API Key veya \"eyJ\" ile başlayan Read Access Token bekleniyor."), null);
            }

            string url = ApiBase + relativePath;
            if (_mode == AuthMode.ApiKey)
            {
                url += (relativePath.Contains('?') ? "&" : "?") + "api_key=" + Uri.EscapeDataString(_key!);
            }
            using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(url, UriKind.Absolute));
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            if (_mode == AuthMode.Bearer)
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _key);
            }

            try
            {
                using var response = await _http.SendAsync(request, ct);
                int code = (int)response.StatusCode;
                if (response.StatusCode == HttpStatusCode.Unauthorized)
                {
                    _logger.LogWarning("TMDB {Purpose}: 401 (anahtar reddedildi), kimlik türü {Auth}", purpose, AuthDescription);
                    return (new TmdbCallResult(TmdbStatus.Unauthorized,
                        $"TMDB 401 döndürdü: anahtar reddedildi. Kullanılan kimlik türü: {AuthDescription}. Anahtarı TMDB > Settings > API sayfasından kontrol edin.", code), null);
                }
                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogWarning("TMDB {Purpose}: beklenmeyen HTTP {Status}", purpose, code);
                    return (new TmdbCallResult(TmdbStatus.UnexpectedStatus,
                        $"TMDB beklenmeyen bir yanıt verdi (HTTP {code}{(code == 429 ? ", istek sınırı aşıldı" : "")}).", code), null);
                }
                await using var stream = await response.Content.ReadAsStreamAsync(ct);
                var json = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
                return (new TmdbCallResult(TmdbStatus.Ok, "ok", code), json);
            }
            catch (Exception ex) when (ex is TaskCanceledException && !ct.IsCancellationRequested)
            {
                _logger.LogWarning("TMDB {Purpose}: zaman aşımı", purpose);
                return (new TmdbCallResult(TmdbStatus.Timeout, "TMDB'ye bağlanırken zaman aşımı oluştu (10 sn)."), null);
            }
            catch (HttpRequestException ex)
            {
                _logger.LogWarning("TMDB {Purpose}: ağ hatası {Error}", purpose, ex.Message);
                return (new TmdbCallResult(TmdbStatus.NetworkError, "TMDB'ye ulaşılamadı (ağ hatası): " + ex.Message), null);
            }
            catch (JsonException)
            {
                _logger.LogWarning("TMDB {Purpose}: JSON çözülemedi", purpose);
                return (new TmdbCallResult(TmdbStatus.UnexpectedResponse, "TMDB beklenmeyen bir yanıt verdi (JSON çözülemedi)."), null);
            }
        }

        private static TmdbMovie ParseMovie(JsonElement item)
        {
            int id = item.TryGetProperty("id", out var idEl) && idEl.TryGetInt32(out int i) ? i : 0;
            string title = Str(item, "title");
            string original = Str(item, "original_title");
            int? year = null;
            string date = Str(item, "release_date");
            if (date.Length >= 4 && int.TryParse(date.AsSpan(0, 4), NumberStyles.None, CultureInfo.InvariantCulture, out int y))
            {
                year = y;
            }
            string? posterPath = Str(item, "poster_path");
            if (!PosterPathPattern.IsMatch(posterPath))
            {
                posterPath = null;
            }
            int votes = item.TryGetProperty("vote_count", out var v) && v.TryGetInt32(out int vc) ? vc : 0;
            return new TmdbMovie(id, title, original, year, posterPath, votes);
        }

        private static string Str(JsonElement item, string name) =>
            item.TryGetProperty(name, out var el) && el.ValueKind == JsonValueKind.String ? el.GetString() ?? string.Empty : string.Empty;

        /// <summary>
        /// Başlık karşılaştırması için normalleştirme: Türkçe harfler sadeleştirilir, aksanlar atılır,
        /// küçük harfe çevrilir, harf/rakam dışındaki her şey (noktalama, boşluk) silinir.
        /// </summary>
        public static string NormalizeTitle(string? text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return string.Empty;
            }
            string s = text.Replace('İ', 'i').Replace('I', 'i').Replace('ı', 'i').ToLowerInvariant().Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder(s.Length);
            foreach (char ch in s)
            {
                if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark)
                {
                    continue;
                }
                if (char.IsLetterOrDigit(ch))
                {
                    sb.Append(ch);
                }
            }
            return sb.ToString().Normalize(NormalizationForm.FormC);
        }
    }
}
```

### A.2 `Services/PosterFetchService.cs`

```csharp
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
```

### A.3 `ViewModels/PosterViewModels.cs`

```csharp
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
```

### A.4 `Areas/Admin/Views/Films/PosterFetchResult.cshtml`

```cshtml
@model PosterFetchSummary
@{
    ViewData["Title"] = "TMDB Afiş Özeti";
}
<div class="d-flex justify-content-between align-items-center mb-3">
    <h2 class="h5 mb-0"><i class="bi bi-images text-accent"></i> TMDB afiş işlemi özeti
        <span class="badge text-bg-secondary ms-1">@(Model.RefreshAll ? "Tümünü yeniden getir" : "Eksik afişler")</span>
    </h2>
    <a asp-action="Index" class="btn btn-outline-secondary btn-sm"><i class="bi bi-arrow-left"></i> Film listesine dön</a>
</div>

@if (Model.AbortReason != null)
{
    <div class="alert alert-danger"><i class="bi bi-exclamation-triangle"></i> <strong>İşlem durduruldu:</strong> @Model.AbortReason</div>
}

<div class="row row-cols-2 row-cols-md-5 g-3 mb-4">
    <div class="col"><div class="stat-tile"><div class="stat-value">@Model.TotalFilms</div><div class="stat-label">Toplam film</div></div></div>
    <div class="col"><div class="stat-tile blue"><div class="stat-value">@Model.Processed</div><div class="stat-label">İşlenen</div></div></div>
    <div class="col"><div class="stat-tile green"><div class="stat-value">@Model.Downloaded</div><div class="stat-label">İndirilen afiş</div></div></div>
    <div class="col"><div class="stat-tile red"><div class="stat-value">@Model.Failures.Count</div><div class="stat-label">Bulunamayan</div></div></div>
    <div class="col"><div class="stat-tile amber"><div class="stat-value">@(Model.SkippedExisting + Model.SkippedExternal)</div><div class="stat-label">Dokunulmayan</div></div></div>
</div>
<p class="small text-muted">
    Dokunulmayan: @Model.SkippedExisting film dosyası diskte duran yerel afişe sahip@(Model.RefreshAll ? "" : " (yenilemek için \"Tümünü yeniden getir\")"),
    @Model.SkippedExternal film dış https afişine sahip. Süre: @Model.Duration.TotalSeconds.ToString("0") sn.
</p>

<div class="cc-card mb-4">
    <div class="card-header p-3"><i class="bi bi-x-circle text-danger"></i> Bulunamayan / işlenemeyen filmler (@Model.Failures.Count)</div>
    @if (Model.Failures.Count == 0)
    {
        <div class="empty-state py-3">Kayıt yok.</div>
    }
    else
    {
        <div class="table-responsive">
            <table class="table table-sm align-middle mb-0">
                <thead><tr><th>Film</th><th>Yıl</th><th>Neden</th><th></th></tr></thead>
                <tbody>
                    @foreach (var f in Model.Failures)
                    {
                        <tr>
                            <td>@f.Title</td>
                            <td>@f.Year</td>
                            <td class="small">@f.Reason</td>
                            <td class="text-end"><a class="btn btn-sm btn-outline-info" asp-action="Edit" asp-route-id="@f.FilmId" title="Elle afiş ekle"><i class="bi bi-pencil"></i></a></td>
                        </tr>
                    }
                </tbody>
            </table>
        </div>
    }
</div>

<div class="cc-card">
    <div class="card-header p-3"><i class="bi bi-check-circle text-accent"></i> İndirilen afişler (@Model.Downloaded)</div>
    @if (Model.Successes.Count == 0)
    {
        <div class="empty-state py-3">Kayıt yok.</div>
    }
    else
    {
        <div class="table-responsive">
            <table class="table table-sm align-middle mb-0">
                <thead><tr><th style="width: 60px"></th><th>Film</th><th>Yıl</th><th>TMDB eşleşmesi</th></tr></thead>
                <tbody>
                    @foreach (var s in Model.Successes)
                    {
                        <tr>
                            <td><a asp-action="Details" asp-route-id="@s.FilmId"><partial name="_FilmPoster" model='new FilmPosterModel(s.Title, s.Year, s.PosterUrl, "sm")' /></a></td>
                            <td><a asp-action="Details" asp-route-id="@s.FilmId">@s.Title</a></td>
                            <td>@s.Year</td>
                            <td class="small text-muted">@s.TmdbTitle</td>
                        </tr>
                    }
                </tbody>
            </table>
        </div>
    }
</div>
```

### A.5 `Database/03_poster_paths.sql`  silindi

Dosyayı projeden silin. README bölüm 13, `Docs/TESLIM_REHBERI.md` ve `Docs/AFIS_DESTEGI.md` içindeki 03 betiği ve dosya adı tablosu adımları kaldırıldı.

---

## B. Değişen dosyalar (BUL/DEĞİŞTİR)

### B.1 `Program.cs`

**Değişiklik 1** — eski dosyada yaklaşık **satır 30**:

BUL:
```csharp
builder.Services.AddSingleton<PasswordHasher>();
builder.Services.AddScoped<DataSeeder>();
builder.Services.AddSingleton<PosterStorage>();
// İsteğe bağlı TMDB afiş araması: anahtar "Tmdb:ApiKey" (User Secrets önerilir). Boşsa özellik kapalı kalır.
builder.Services.AddHttpClient<TmdbClient>();

// Afiş yükleme sınırı: 2 MB dosya + form alanları için küçük pay (PosterStorage.MaxRequestBytes).
// Asıl 2 MB kontrolü PosterStorage.ValidateUploadAsync'te yapılır ve kullanıcıya mesaj gösterilir.
```
DEĞİŞTİR:
```csharp
builder.Services.AddSingleton<PasswordHasher>();
builder.Services.AddScoped<DataSeeder>();
builder.Services.AddSingleton<PosterStorage>();
// TMDB afiş araması/indirmesi: anahtar "Tmdb:ApiKey" (User Secrets önerilir). Boşsa özellik kapalı kalır.
// RemoveAllLoggers: HttpClient'ın istek adresi/başlık logları kapatılır; api_key veya Bearer token log'a düşmez.
builder.Services.AddHttpClient<TmdbClient>().RemoveAllLoggers();
builder.Services.AddScoped<PosterFetchService>();

// Afiş yükleme sınırı: 2 MB dosya + form alanları için küçük pay (PosterStorage.MaxRequestBytes).
// Asıl 2 MB kontrolü PosterStorage.ValidateUploadAsync'te yapılır ve kullanıcıya mesaj gösterilir.
```

### B.2 `Data/FilmRepository.cs`

**Değişiklik 1** — eski dosyada yaklaşık **satır 306**:

BUL:
```csharp
                DbHelper.P("@id", SqlDbType.Int, excludeFilmId));
        }

        /// <summary>Açılır listeler için tüm filmler (başlığa göre).</summary>
        public Task<List<FilmShortItem>> GetAllShortAsync()
        {
```
DEĞİŞTİR:
```csharp
                DbHelper.P("@id", SqlDbType.Int, excludeFilmId));
        }

        /// <summary>Toplu TMDB afiş getirme için tüm filmlerin kimlik, başlık, yıl ve mevcut afiş bilgisi.</summary>
        public Task<List<PosterTarget>> GetPosterTargetsAsync()
        {
            const string sql = @"
SELECT FilmId, Title, OriginalTitle, ReleaseYear, PosterUrl
FROM dbo.Films
ORDER BY Title, ReleaseYear;";
            return _db.QueryAsync(sql, r => new PosterTarget(
                r.GetInt("FilmId"),
                r.GetStr("Title"),
                r.GetStrOrNull("OriginalTitle"),
                r.GetInt("ReleaseYear"),
                r.GetStrOrNull("PosterUrl")));
        }

        /// <summary>Yalnızca afiş alanını günceller (null = afiş yok, CSS kutusu gösterilir).</summary>
        public Task<int> UpdatePosterUrlAsync(int filmId, string? posterUrl)
        {
            return _db.ExecuteAsync(
                "UPDATE dbo.Films SET PosterUrl = @url WHERE FilmId = @id;",
                DbHelper.P("@url", SqlDbType.NVarChar, posterUrl, 500),
                DbHelper.P("@id", SqlDbType.Int, filmId));
        }

        /// <summary>Açılır listeler için tüm filmler (başlığa göre).</summary>
        public Task<List<FilmShortItem>> GetAllShortAsync()
        {
```

### B.3 `Services/PosterStorage.cs`

**Değişiklik 1** — eski dosyada yaklaşık **satır 72**:

BUL:
```csharp
        }

        /// <summary>
        /// Afiş yerel bir dosyaysa ("/posters/..." ve kalıba uygun) diskten siler. Bağlantılara ve klasör
        /// dışına çıkan yollara dokunmaz. Hata sessizce loglanır; asıl işlemi (kayıt/silme) bozmaz.
        /// </summary>
        public void DeleteIfLocal(string? posterUrl)
        {
            if (!TryGetLocalFileName(posterUrl, out string fileName))
            {
                return;
            }
            string fullPath = Path.GetFullPath(Path.Combine(_folder, fileName));
            // Ek güvenlik: birleşik yol gerçekten posters klasörünün içinde mi?
            if (!fullPath.StartsWith(_folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }
```
DEĞİŞTİR:
```csharp
        }

        /// <summary>
        /// TMDB'den indirilmiş, imzası doğrulanmış baytları GUID adıyla kaydeder (en fazla 2 MB).
        /// </summary>
        public async Task<string> SaveBytesAsync(byte[] data, CancellationToken ct = default)
        {
            if (data.Length == 0 || data.Length > MaxFileBytes)
            {
                throw new InvalidOperationException("Afiş boyutu geçersiz.");
            }
            string ext = DetectImageExtension(data)
                         ?? throw new InvalidOperationException("Afiş içeriği geçerli bir resim değil.");
            Directory.CreateDirectory(_folder);
            string fileName = Guid.NewGuid().ToString("N") + ext;
            await using (var stream = new FileStream(Path.Combine(_folder, fileName), FileMode.CreateNew, FileAccess.Write))
            {
                await stream.WriteAsync(data, ct);
            }
            return WebFolder + fileName;
        }

        /// <summary>
        /// "/posters/..." yolu güvenli bir ada sahip VE dosya wwwroot/posters içinde gerçekten varsa true.
        /// Kalıba uymayan veya klasör dışına çıkan yollar için false (dosya sistemine bakılmaz).
        /// </summary>
        public bool LocalFileExists(string? posterUrl)
        {
            string? fullPath = ResolveLocalPath(posterUrl);
            return fullPath != null && File.Exists(fullPath);
        }

        /// <summary>Güvenli yerel afiş yolunu wwwroot/posters içindeki tam dosya yoluna çevirir; değilse null.</summary>
        private string? ResolveLocalPath(string? posterUrl)
        {
            if (!TryGetLocalFileName(posterUrl, out string fileName))
            {
                return null;
            }
            string fullPath = Path.GetFullPath(Path.Combine(_folder, fileName));
            return fullPath.StartsWith(_folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ? fullPath : null;
        }

        /// <summary>
        /// Afiş yerel bir dosyaysa ("/posters/..." ve kalıba uygun) diskten siler. Bağlantılara ve klasör
        /// dışına çıkan yollara dokunmaz. Hata sessizce loglanır; asıl işlemi (kayıt/silme) bozmaz.
        /// </summary>
        public void DeleteIfLocal(string? posterUrl)
        {
            // Yalnızca kalıba uyan ve tam yolu wwwroot/posters içinde kalan dosyalar silinir.
            string? fullPath = ResolveLocalPath(posterUrl);
            if (fullPath == null)
            {
                return;
            }
```

**Değişiklik 2** — eski dosyada yaklaşık **satır 96**:

BUL:
```csharp
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _logger.LogWarning(ex, "Afiş dosyası silinemedi: {File}", fileName);
            }
        }

```
DEĞİŞTİR:
```csharp
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _logger.LogWarning(ex, "Afiş dosyası silinemedi: {File}", Path.GetFileName(fullPath));
            }
        }

```

**Değişiklik 3** — eski dosyada yaklaşık **satır 145**:

BUL:
```csharp
                    read += n;
                }
            }
            // JPEG: FF D8 FF
            if (read >= 3 && header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF)
            {
                return ".jpg";
            }
            // PNG: 89 50 4E 47 0D 0A 1A 0A
            if (read >= 8 && header[0] == 0x89 && header[1] == 0x50 && header[2] == 0x4E && header[3] == 0x47
                && header[4] == 0x0D && header[5] == 0x0A && header[6] == 0x1A && header[7] == 0x0A)
            {
                return ".png";
            }
            // WEBP: "RIFF" ???? "WEBP"
            if (read >= 12 && header[0] == (byte)'R' && header[1] == (byte)'I' && header[2] == (byte)'F' && header[3] == (byte)'F'
                && header[8] == (byte)'W' && header[9] == (byte)'E' && header[10] == (byte)'B' && header[11] == (byte)'P')
            {
                return ".webp";
```
DEĞİŞTİR:
```csharp
                    read += n;
                }
            }
            return DetectImageExtension(header.AsSpan(0, read));
        }

        /// <summary>Baytların ilk kısmına (imza / magic bytes) bakarak gerçek türü bulur: ".jpg", ".png", ".webp" veya null.</summary>
        public static string? DetectImageExtension(ReadOnlySpan<byte> header)
        {
            // JPEG: FF D8 FF
            if (header.Length >= 3 && header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF)
            {
                return ".jpg";
            }
            // PNG: 89 50 4E 47 0D 0A 1A 0A
            if (header.Length >= 8 && header[0] == 0x89 && header[1] == 0x50 && header[2] == 0x4E && header[3] == 0x47
                && header[4] == 0x0D && header[5] == 0x0A && header[6] == 0x1A && header[7] == 0x0A)
            {
                return ".png";
            }
            // WEBP: "RIFF" ???? "WEBP"
            if (header.Length >= 12 && header[0] == (byte)'R' && header[1] == (byte)'I' && header[2] == (byte)'F' && header[3] == (byte)'F'
                && header[8] == (byte)'W' && header[9] == (byte)'E' && header[10] == (byte)'B' && header[11] == (byte)'P')
            {
                return ".webp";
```

### B.4 `Areas/Admin/Controllers/FilmsController.cs`

**Değişiklik 1** — eski dosyada yaklaşık **satır 38**:

BUL:
```csharp
        [HttpGet]
        public async Task<IActionResult> TmdbSearch(string? title, int? year, CancellationToken cancellationToken)
        {
            var result = await _tmdb.SearchAsync(title ?? string.Empty, year, cancellationToken);
            return Json(result);
        }

        public async Task<IActionResult> Index([FromQuery] FilmFilter filter)
        {
            filter.PageSize = 10;
```
DEĞİŞTİR:
```csharp
        [HttpGet]
        public async Task<IActionResult> TmdbSearch(string? title, int? year, CancellationToken cancellationToken)
        {
            var result = await _tmdb.SearchPosterOptionsAsync(title ?? string.Empty, year, cancellationToken);
            return Json(result);
        }

        /// <summary>"TMDB bağlantısını test et": tek hafif istek; sonuç gerçek sebebiyle gösterilir.</summary>
        [HttpPost]
        public async Task<IActionResult> TmdbTest(CancellationToken cancellationToken)
        {
            var result = await _tmdb.TestConnectionAsync(cancellationToken);
            if (result.Ok)
            {
                Success(result.Message);
            }
            else
            {
                Error(result.Message);
            }
            return RedirectToAction(nameof(Index));
        }

        /// <summary>
        /// Toplu afiş getirme. refreshAll=false: eksik/kırık afişler; true: yerel afişler de yenilenir (onay penceresiyle).
        /// İşlem, kullanıcı sayfadan ayrılsa da yarım kalmasın diye istek iptaline bağlanmaz.
        /// </summary>
        [HttpPost]
        public async Task<IActionResult> FetchPosters([FromServices] PosterFetchService fetcher, bool refreshAll = false)
        {
            var summary = await fetcher.RunAsync(refreshAll, CancellationToken.None);
            if (summary == null)
            {
                Error("Başka bir toplu afiş işlemi sürüyor. Bitmesini bekleyin.");
                return RedirectToAction(nameof(Index));
            }
            return View("PosterFetchResult", summary);
        }

        public async Task<IActionResult> Index([FromQuery] FilmFilter filter)
        {
            filter.PageSize = 10;
```

### B.5 `Areas/Admin/Views/Films/Index.cshtml`

**Değişiklik 1** — eski dosyada yaklaşık **satır 1**:

BUL:
```cshtml
@model FilmIndexViewModel
@{
    ViewData["Title"] = "Filmler";
    var f = Model.Filter;
```
DEĞİŞTİR:
```cshtml
@model FilmIndexViewModel
@inject TmdbClient Tmdb
@{
    ViewData["Title"] = "Filmler";
    var f = Model.Filter;
```

**Değişiklik 2** — eski dosyada yaklaşık **satır 17**:

BUL:
```cshtml
    <span class="text-muted">Toplam @Model.Result.TotalCount film</span>
    <a class="btn btn-accent" asp-action="Create"><i class="bi bi-plus-lg"></i> Yeni film</a>
</div>
<form method="get" asp-action="Index" class="cc-card p-3 mb-3">
    <div class="row g-2 align-items-end">
        <div class="col-md-3">
```
DEĞİŞTİR:
```cshtml
    <span class="text-muted">Toplam @Model.Result.TotalCount film</span>
    <a class="btn btn-accent" asp-action="Create"><i class="bi bi-plus-lg"></i> Yeni film</a>
</div>
<div class="cc-card p-3 mb-3">
    <div class="d-flex flex-wrap align-items-center gap-2">
        <span class="fw-bold me-1"><i class="bi bi-images text-accent"></i> TMDB afişleri</span>
        <span class="small text-muted me-auto">Kimlik: @Tmdb.AuthDescription</span>
        <form asp-action="TmdbTest" method="post" class="d-inline" data-busy-form>
            <button type="submit" class="btn btn-sm btn-outline-info"><i class="bi bi-plug"></i> TMDB bağlantısını test et</button>
        </form>
        <form asp-action="FetchPosters" method="post" class="d-inline" data-busy-form>
            <button type="submit" class="btn btn-sm btn-accent"><i class="bi bi-cloud-download"></i> Eksik afişleri TMDB'den getir</button>
        </form>
        <button type="button" class="btn btn-sm btn-outline-warning"
                data-bs-toggle="modal" data-bs-target="#confirmDeleteModal"
                data-url="@Url.Action("FetchPosters", new { refreshAll = true })"
                data-text="Dış https afişleri dışındaki TÜM filmlerin afişleri TMDB'den yeniden indirilecek; eski yerel afiş dosyaları wwwroot/posters klasöründen silinecek. İşlem 1-2 dakika sürebilir. Devam edilsin mi?"
                data-button="Evet, tümünü yeniden getir">
            <i class="bi bi-arrow-repeat"></i> Tümünü yeniden getir
        </button>
    </div>
    <div class="small text-muted mt-2">
        "Eksik" = afişi boş olan veya <code>/posters/...</code> yolu olup dosyası diskte bulunmayan filmler. Dış https afişlerine dokunulmaz.
        İşlem sürerken sayfadan ayrılmayın; bitince özet sayfası açılır.
    </div>
</div>

<form method="get" asp-action="Index" class="cc-card p-3 mb-3">
    <div class="row g-2 align-items-end">
        <div class="col-md-3">
```

### B.6 `Views/Shared/_DeleteModal.cshtml`

**Değişiklik 1** — eski dosyada yaklaşık **satır 1**:

BUL:
```cshtml
@*
    Ortak silme onay modalı. Tetikleyen butonun data-url değeri forma action olarak atanır.
    Form POST + antiforgery token içerir (form tag helper otomatik ekler).
*@
<div class="modal fade" id="confirmDeleteModal" tabindex="-1" aria-labelledby="confirmDeleteTitle" aria-hidden="true">
    <div class="modal-dialog modal-dialog-centered">
```
DEĞİŞTİR:
```cshtml
@*
    Ortak silme onay modalı. Tetikleyen butonun data-url değeri forma action olarak atanır.
    Form POST + antiforgery token içerir. action="#" sabit yazıldığı için form tag helper token'ı
    kendiliğinden EKLEMEZ; asp-antiforgery="true" bu yüzden zorunludur.
*@
<div class="modal fade" id="confirmDeleteModal" tabindex="-1" aria-labelledby="confirmDeleteTitle" aria-hidden="true">
    <div class="modal-dialog modal-dialog-centered">
```

**Değişiklik 2** — eski dosyada yaklaşık **satır 15**:

BUL:
```cshtml
            </div>
            <div class="modal-footer border-secondary">
                <button type="button" class="btn btn-outline-secondary" data-bs-dismiss="modal">Vazgeç</button>
                <form id="confirmDeleteForm" method="post" action="#">
                    <button type="submit" id="confirmDeleteButton" class="btn btn-danger">Evet, sil</button>
                </form>
            </div>
```
DEĞİŞTİR:
```cshtml
            </div>
            <div class="modal-footer border-secondary">
                <button type="button" class="btn btn-outline-secondary" data-bs-dismiss="modal">Vazgeç</button>
                <form id="confirmDeleteForm" method="post" action="#" asp-antiforgery="true">
                    <button type="submit" id="confirmDeleteButton" class="btn btn-danger">Evet, sil</button>
                </form>
            </div>
```

### B.7 `wwwroot/js/site.js`

**Değişiklik 1** — eski dosyada yaklaşık **satır 146**:

BUL:
```javascript
            .finally(function () { button.disabled = false; });
    });
})();
```
DEĞİŞTİR:
```javascript
            .finally(function () { button.disabled = false; });
    });
})();
// Uzun süren POST'larda (TMDB testi, toplu afiş getirme, onay penceresi) çift tıklamayı önle ve "İşleniyor" göster.
(function () {
    document.querySelectorAll('form[data-busy-form], #confirmDeleteForm').forEach(function (form) {
        form.addEventListener('submit', function () {
            var button = form.querySelector('button[type=submit]');
            if (!button) return;
            setTimeout(function () {   // önce gönderim başlasın, sonra düğme kilitlensin
                button.disabled = true;
                button.textContent = 'İşleniyor...';
            }, 0);
        });
    });
})();
```


---

## C. Test sonuçları

**Sahte TMDB ile (gerçek veri tabanı ve gerçek `wwwroot/posters`):**

| Durum | Beklenen | Sonuç |
|---|---|---|
| Film 1: `/posters/baslangic-2010.jpg`, dosya yok | Eksik → işlenir | ✔ Yeni GUID afiş |
| Film 2: `/posters/var-test.png`, dosya var | Eksik modunda atlanır; Tümü modunda yenilenir, eski dosya silinir | ✔ / ✔ |
| Film 3: `https://example.com/a.jpg` | Hiçbir modda dokunulmaz | ✔ |
| Film 4: `/posters/../../appsettings.json` | Geçersiz yol → eksik sayılır; klasör dışına dokunulmaz | ✔ |
| Doğru aday + 3 yanıltıcı aday (farklı yıl, farklı ad, az oy) | Doğru olan seçilir | ✔ (35 filmin hepsinde) |
| Uzak: sonuç yok | "TMDB'de sonuç bulunamadı." | ✔ |
| Zodyak: TMDB yılı 2006 | "Yıl eşleşmedi (TMDB'deki yıl: 2006)." | ✔ |
| Jaws: afiş yok | "TMDB'de bu filmin afişi yok." | ✔ |
| Cinnet: HTML içerik | "İndirilen dosya geçerli bir resim değil (imza kontrolü)." + kırık yol temizlendi | ✔ |
| Yaratık: 3 MB | "Afiş 2 MB'tan büyük, indirilmedi." | ✔ |
| 32 karakterlik anahtar | Tüm API isteklerinde `api_key`, resim isteklerinde kimlik yok | ✔ |
| `eyJ...` token | Tüm API isteklerinde Bearer, resim isteklerinde kimlik yok | ✔ |
| `abc123` | "Anahtarın biçimi tanınmadı...", ağa istek yok, işlem durur | ✔ |
| Hostlar | 111 isteğin hepsi `api.themoviedb.org` veya `image.tmdb.org` | ✔ |

**Tarayıcıda, gerçek TMDB sunucusuna karşı:**
- Anahtar yokken: "TMDB anahtarı tanımlı değil...".
- Sahte 32 karakterlik anahtarla **Test**: "TMDB 401 döndürdü: anahtar reddedildi. Kullanılan kimlik türü: API Key (api_key parametresi)..."
- **Eksik afişleri getir:** özet sayfası "İşlem durduruldu: ..." ve veri değişmedi.
- **Tümünü yeniden getir:** onay penceresi açıldı, onaylanınca özet sayfası geldi.
- **Güvenlik:** Token'sız POST 400 döndü. Sunucu logunda anahtar metni arandı, bulunmadı.

Testten sonra sahte anahtar User Secrets'tan silindi, test dosyaları temizlendi ve veri tabanı `00_full_setup.sql` ile temiz örnek veriye döndürüldü.

---

## D. Test adımları (sizin yapacaklarınız)

**Hazırlık**
1. TMDB > Settings > API sayfasından API Key'i **veya** API Read Access Token'ı kopyalayın.
2. Proje klasöründe:
   ```powershell
   dotnet user-secrets set "Tmdb:ApiKey" "ANAHTARINIZ"
   ```
3. Uygulamayı yeniden başlatın, `elif.sezgin` / `Elif123!` ile girin, **Yönetim Paneli > Filmler**.

**Bağlantı testi (E, C, D)**
4. Üstteki kutuda "Kimlik: API Key (api_key parametresi)" veya "Read Access Token (Bearer başlığı)" yazmalı. Hangisini girdiyseniz o.
5. **TMDB bağlantısını test et** → yeşil "TMDB bağlantısı başarılı. Kimlik türü: ...".
6. Bilerek bozun: anahtarın son harfini değiştirip yeniden başlatın → test → kırmızı "TMDB 401 döndürdü: anahtar reddedildi...". `abc` girin → "biçimi tanınmadı". Anahtarı silin (`dotnet user-secrets remove "Tmdb:ApiKey"`) → "anahtar tanımlı değil". İnternet bağlantısını kesip deneyin → "ağ hatası" veya "zaman aşımı". Sonra doğru anahtarı geri girin.

**Eksik afişler (A, F, G)**
7. Kırık yol hazırlayın (sorununuzdaki durumu taklit eder). SSMS'de çalıştırın:
   `UPDATE dbo.Films SET PosterUrl = N'/posters/yok-boyle-dosya.jpg' WHERE FilmId IN (1, 2);`
   `UPDATE dbo.Films SET PosterUrl = N'https://example.com/dis.jpg' WHERE FilmId = 3;`
8. **Eksik afişleri TMDB'den getir** → düğme "İşleniyor..." olur. 42 film için yaklaşık 30–60 sn sürer; sayfadan ayrılmayın.
9. Özet sayfası: 1 film (`https`) "Dokunulmayan", 41 film "İşlenen". İndirilen afişler tablosunda küçük afişler ve "TMDB eşleşmesi" sütununda bulunan başlık, yıl ve oy sayısı görünür. Bulunamayan varsa başlık, yıl ve neden listelenir.
10. `wwwroot/posters` klasöründe 32 karakterlik GUID adlı dosyalar oluşur. Film 1 ve 2 artık afişli. Film 3'ün `PosterUrl`'i hâlâ `https://example.com/dis.jpg` (CSS kutusu görünür, çünkü adres sahte).
11. `/Films` → afişler görünür; bulunamayan filmler CSS kutusunda.
12. **Eksik afişleri getir**'e tekrar basın → "İşlenen 0" (veya yalnızca daha önce bulunamayanlar), indirilen 0. Dosyası duran afişler atlanır.

**Tümünü yeniden getir (B)**
13. Klasördeki dosya adlarını not edin → **Tümünü yeniden getir** → onay penceresi → **Evet, tümünü yeniden getir**.
14. Özet: dosyası olan filmler de işlendi. Klasörde eski GUID dosyaları silinmiş, yenileri gelmiş olmalı. `https` afişli film yine dokunulmadan kalır.

**Yanlış afiş kontrolü (G)**
15. Aynı adlı farklı filmleri olan bir yapım seçin (ör. Yedi / Se7en 1995, Yaratık / Alien 1979). Afişin doğru yılın filmine ait olduğunu detay sayfasında kontrol edin. Emin olmadığınız film varsa düzenleme formundan elle değiştirin.

**Güvenlik (H)**
16. Uygulamanın konsol çıktısında anahtarınızın geçmediğini kontrol edin (yalnızca "TMDB test: 401..." gibi kısa satırlar ve özet satırı olmalı).
17. Onay penceresi düzeltmesi: Günlüğüm > bir logda **Sil** → **Evet, sil** → "Günlük kaydı silindi."

**Bilinen davranışlar**
- Eşleştirme sıkı olduğu için TMDB'deki yıl farklıysa (festival gösterimi vb.) film "Yıl eşleşmedi (TMDB'deki yıl: ...)" nedeniyle bulunamayanlara düşer. Böyle filmler için düzenleme formundaki "Afişi TMDB'den bul" ile elle seçim yapın.
- Asya filmlerinde TMDB'nin `original_title` alanı kendi alfabesindedir (ör. 기생충). Bu filmler Türkçe adın TMDB'deki Türkçe başlıkla eşleşmesine bağlıdır. TMDB'de Türkçe çevirisi yoksa "Başlık eşleşmedi" görülebilir.
- Özet sayfası POST yanıtıdır; tarayıcıda yenilerseniz form yeniden gönderilir ve işlem tekrar çalışır. Tekrar çalışması zararsızdır, yalnızca eksikleri işler.
