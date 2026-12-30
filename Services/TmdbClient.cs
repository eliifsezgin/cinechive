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

    /// <summary>Oyuncu: ad, karakter ve (varsa) TMDB'deki küçük fotoğraf adresi.</summary>
    public record TmdbCastMember(string Name, string Character, string? ProfileUrl);

    /// <summary>TMDB film ayrıntısı: film formunu doldurmak ve detay sayfasında oyuncu/fragman göstermek için.</summary>
    public record TmdbMovieDetails(
        int Id, string Title, string OriginalTitle, int? Year, int? Runtime, string Overview,
        string? PosterPath, IReadOnlyList<string> Genres, IReadOnlyList<string> Directors,
        IReadOnlyList<TmdbCastMember> Cast, string? TrailerKey)
    {
        public string? PosterUrl => PosterPath == null ? null : TmdbClient.ImageBase + "w500" + PosterPath;
    }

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
        /// <summary>YouTube video kimliği: 11 karakter (harf, rakam, _ ve -). Gömme adresine yalnızca bu biçim girer.</summary>
        public static readonly Regex YoutubeKeyPattern = new(@"^[A-Za-z0-9_-]{11}$", RegexOptions.CultureInvariant);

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

        /// <summary>
        /// Film ayrıntısı: tek istekte bilgiler + ekip/oyuncular (credits) + videolar.
        /// Türkçe veri istenir; fragman için Türkçe ve İngilizce videolara bakılır.
        /// </summary>
        public async Task<(TmdbCallResult Result, TmdbMovieDetails? Details)> GetMovieDetailsAsync(int tmdbId, CancellationToken ct)
        {
            if (tmdbId <= 0)
            {
                return (new TmdbCallResult(TmdbStatus.UnexpectedResponse, "Geçersiz TMDB kimliği."), null);
            }
            // tmdbId bir int olduğu için adrese yalnızca rakam girer
            string path = "movie/" + tmdbId.ToString(CultureInfo.InvariantCulture)
                        + "?language=tr-TR&append_to_response=credits,videos&include_video_language=tr,en";
            var (result, json) = await GetJsonAsync(path, "film ayrıntısı", ct);
            if (!result.Ok)
            {
                return (result, null);
            }
            using (json)
            {
                var root = json!.RootElement;
                var basic = ParseMovie(root);
                int? runtime = root.TryGetProperty("runtime", out var rt) && rt.TryGetInt32(out int rv) && rv > 0 ? rv : null;

                var genres = new List<string>();
                if (root.TryGetProperty("genres", out var g) && g.ValueKind == JsonValueKind.Array)
                {
                    foreach (var item in g.EnumerateArray())
                    {
                        string name = Str(item, "name");
                        if (name.Length > 0) genres.Add(name);
                    }
                }

                var directors = new List<string>();
                var cast = new List<TmdbCastMember>();
                if (root.TryGetProperty("credits", out var credits))
                {
                    if (credits.TryGetProperty("crew", out var crew) && crew.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var item in crew.EnumerateArray())
                        {
                            if (Str(item, "job") == "Director")
                            {
                                string name = Str(item, "name");
                                if (name.Length > 0 && !directors.Contains(name)) directors.Add(name);
                            }
                        }
                    }
                    if (credits.TryGetProperty("cast", out var castEl) && castEl.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var item in castEl.EnumerateArray().Take(12))
                        {
                            string profile = Str(item, "profile_path");
                            cast.Add(new TmdbCastMember(Str(item, "name"), Str(item, "character"),
                                PosterPathPattern.IsMatch(profile) ? ImageBase + "w185" + profile : null));
                        }
                    }
                }

                // Fragman: YouTube'daki resmi "Trailer" önce; Türkçe varsa o seçilir. Anahtar biçimi doğrulanır.
                string? trailer = null;
                if (root.TryGetProperty("videos", out var videos) && videos.TryGetProperty("results", out var vr) && vr.ValueKind == JsonValueKind.Array)
                {
                    trailer = vr.EnumerateArray()
                        .Where(v => Str(v, "site") == "YouTube" && YoutubeKeyPattern.IsMatch(Str(v, "key")))
                        .OrderByDescending(v => Str(v, "type") == "Trailer")
                        .ThenByDescending(v => Str(v, "iso_639_1") == "tr")
                        .ThenByDescending(v => v.TryGetProperty("official", out var o) && o.ValueKind == JsonValueKind.True)
                        .Select(v => Str(v, "key"))
                        .FirstOrDefault();
                }

                var details = new TmdbMovieDetails(basic.Id, basic.Title, basic.OriginalTitle, basic.Year, runtime,
                    Str(root, "overview"), basic.PosterPath, genres, directors, cast, trailer);
                return (result, details);
            }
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
