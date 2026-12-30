# Cinechive — Film Afişi Desteği (güncel, birleşik)

Bu belge afiş özelliğinin projeye getirdiği **tüm** değişiklikleri, afiş öncesi hâle göre listeler. TMDB'den otomatik getirme de dahildir.

- **A. Yeni dosyalar:** tam içerik.
- **B. Değişen dosyalar:** BUL/DEĞİŞTİR biçiminde.
- **C.** `wwwroot/posters` klasörü.
- **D.** Güvenlik kontrol listesi.
- **E.** Kontrol sonuçları.
- **F.** Test adımları.

Yalnızca son turun (TMDB otomatik getirme) farklarını görmek için `TMDB_OTOMATIK_AFIS.md` belgesine bakın.

**Durum:** Kod derlendi (`dotnet build`: 0 hata, 0 uyarı). LocalDB üzerinde tarayıcıyla test edildi. Toplu TMDB işlemi, istekleri yakalayıp hazır yanıt veren sahte bir TMDB ile uçtan uca test edildi. Gerçek TMDB sunucusuna karşı yalnızca anahtarın reddedildiği yol denendi, çünkü geçerli bir anahtar yoktu.

**BUL/DEĞİŞTİR nasıl uygulanır:** Her blokta "BUL" metnini dosyada arayın (Visual Studio: Ctrl+F) ve tamamını "DEĞİŞTİR" metniyle değiştirin. Satır numaraları yaklaşıktır; bir dosyadaki bloklar yukarıdan aşağıya sıralıdır.

> Proje klasöründeki dosyalar bu belgedeki son hâlleriyle zaten güncel; bu belge değişiklikleri görmek veya başka bir kopyaya uygulamak içindir.

---

## A. Yeni ve tamamen değişen dosyalar

| Dosya | Durum |
|---|---|
| `Views/Shared/_FilmPoster.cshtml` | Yeni — yeniden kullanılabilir afiş bileşeni |
| `Services/PosterStorage.cs` | Yeni — dosya/bayt doğrulama, GUID ile kaydetme, güvenli silme ve varlık kontrolü, bağlantı doğrulama |
| `Services/TmdbClient.cs` | Yeni — TMDB istemcisi (iki kimlik biçimi, gerçek hata sebebi, afiş indirme) |
| `Services/PosterFetchService.cs` | Yeni — toplu "Afişleri TMDB'den getir" |
| `ViewModels/PosterViewModels.cs` | Yeni — toplu işlem özeti modelleri |
| `Areas/Admin/Views/Films/PosterFetchResult.cshtml` | Yeni — özet sayfası |
| `wwwroot/posters/.gitkeep` | Yeni — boş dosya; klasörün projede kalması için |
| `Areas/Admin/Controllers/FilmsController.cs` | **Tamamen değiştirin** (çok yerde değiştiği için tam içerik verildi) |
| `Views/Shared/_Poster.cshtml` | **Silindi** — yerini `_FilmPoster.cshtml` aldı |

### A.1 `Views/Shared/_FilmPoster.cshtml`

```cshtml
@model FilmPosterModel
@*
    Yeniden kullanılabilir afiş bileşeni.
    - PosterUrl geçerliyse (yerel "/posters/..." veya "https://...") 2:3 kutuda <img> gösterilir; başlık/yıl yazısı gizlenir.
    - PosterUrl boşsa CSS ile çizilen renkli kutu (renk başlıktan üretilir) başlık ve yılla birlikte gösterilir.
    - Resim yüklenemezse onerror <img>'yi kaldırır, "has-img" sınıfını düşürür ve aynı CSS kutusu görünür:
      kırık resim ikonu oluşmaz. İşleyici satır içi yazıldı; site.js sayfanın sonunda yüklendiği için
      resim ondan önce hata verirse de çalışır.
*@
@{
    string? src = UiFormat.SafePosterUrl(Model.PosterUrl);
    string size = Model.Size is "sm" or "lg" ? Model.Size : "md";
}
<div class="poster poster-@size@(src != null ? " has-img" : "")" style="--hue: @UiFormat.PosterHue(Model.Title)">
    @if (src != null)
    {
        <img class="poster-img" src="@src" alt="@Model.Title (@Model.Year) afişi" loading="lazy" decoding="async"
             onerror="this.parentNode.classList.remove('has-img');this.remove();" />
    }
    <div class="poster-title">@Model.Title</div>
    <div class="poster-year">@Model.Year</div>
</div>
```

### A.2 `Services/PosterStorage.cs`

```csharp
using System.Text.RegularExpressions;

namespace Cinechive.Services
{
    /// <summary>
    /// Film afişi dosyalarının güvenli kaydı, silinmesi ve afiş bağlantılarının doğrulanması.
    /// Kurallar:
    /// - Yalnızca .jpg / .jpeg / .png / .webp, en fazla 2 MB.
    /// - Dosya içeriği imza (magic bytes) ile doğrulanır; uzantıya ve Content-Type'a tek başına güvenilmez.
    /// - Dosya wwwroot/posters altına RASTGELE GUID adıyla kaydedilir; kullanıcının dosya adı hiç kullanılmaz.
    /// - Silme yalnızca wwwroot/posters içindeki, kalıba uyan dosya adlarında yapılır (path traversal yok).
    /// - Bağlantılar yalnızca https şemalı mutlak Uri olabilir; sunucu bu adrese hiçbir istek atmaz (SSRF yok).
    /// </summary>
    public class PosterStorage
    {
        public const long MaxFileBytes = 2 * 1024 * 1024;              // 2 MB
        public const long MaxRequestBytes = MaxFileBytes + 512 * 1024;  // 2 MB dosya + form alanları için pay
        public const int MaxLinkLength = 500;                           // Films.PosterUrl NVARCHAR(500)
        public const string WebFolder = "/posters/";

        private static readonly string[] AllowedExtensions = { ".jpg", ".jpeg", ".png", ".webp" };

        // "/posters/" sonrasında izin verilen dosya adı: harf/rakam/tire/alt çizgi + izinli uzantı. "/", "\", ".." olamaz.
        private static readonly Regex LocalNamePattern =
            new(@"^[A-Za-z0-9][A-Za-z0-9_-]{0,150}\.(jpg|jpeg|png|webp)$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

        private readonly string _folder;
        private readonly ILogger<PosterStorage> _logger;

        public PosterStorage(IWebHostEnvironment env, ILogger<PosterStorage> logger)
        {
            _folder = Path.GetFullPath(Path.Combine(env.WebRootPath, "posters"));
            _logger = logger;
        }

        /// <summary>Yüklenen dosyayı doğrular. Geçerliyse null, değilse kullanıcıya gösterilecek mesaj döner.</summary>
        public static async Task<string?> ValidateUploadAsync(IFormFile file)
        {
            if (file.Length > MaxFileBytes)
            {
                return "Dosya 2 MB'tan büyük.";
            }
            string ext = Path.GetExtension(file.FileName ?? string.Empty).ToLowerInvariant();
            if (file.Length == 0 || !AllowedExtensions.Contains(ext))
            {
                return "Geçersiz dosya türü. Yalnızca .jpg, .jpeg, .png veya .webp yükleyebilirsiniz.";
            }
            string? detected = await DetectImageExtensionAsync(file);
            bool extMatches = detected switch
            {
                ".jpg" => ext is ".jpg" or ".jpeg",
                ".png" => ext == ".png",
                ".webp" => ext == ".webp",
                _ => false
            };
            return extMatches ? null : "Geçersiz dosya türü. Dosyanın içeriği geçerli bir JPEG, PNG veya WEBP resmi değil.";
        }

        /// <summary>Doğrulanmış dosyayı GUID adıyla kaydeder ve veri tabanına yazılacak yolu döndürür.</summary>
        public async Task<string> SaveAsync(IFormFile file)
        {
            string ext = await DetectImageExtensionAsync(file)
                         ?? throw new InvalidOperationException("Dosya kaydedilmeden önce doğrulanmalıdır.");
            Directory.CreateDirectory(_folder);
            string fileName = Guid.NewGuid().ToString("N") + ext;
            string fullPath = Path.Combine(_folder, fileName);
            await using (var stream = new FileStream(fullPath, FileMode.CreateNew, FileAccess.Write))
            {
                await file.CopyToAsync(stream);
            }
            return WebFolder + fileName;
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
            try
            {
                if (File.Exists(fullPath))
                {
                    File.Delete(fullPath);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _logger.LogWarning(ex, "Afiş dosyası silinemedi: {File}", Path.GetFileName(fullPath));
            }
        }

        /// <summary>"/posters/ad.jpg" biçimindeki güvenli yerel yolu tanır ve yalnızca dosya adını verir.</summary>
        public static bool TryGetLocalFileName(string? posterUrl, out string fileName)
        {
            fileName = string.Empty;
            if (string.IsNullOrWhiteSpace(posterUrl)
                || !posterUrl.StartsWith(WebFolder, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
            string name = posterUrl.Substring(WebFolder.Length);
            if (!LocalNamePattern.IsMatch(name))
            {
                return false;
            }
            fileName = name;
            return true;
        }

        /// <summary>Yalnızca https şemalı, ana bilgisayar adı olan, 500 karakteri aşmayan mutlak adres.</summary>
        public static bool IsValidHttpsLink(string? link)
        {
            if (string.IsNullOrWhiteSpace(link) || link.Length > MaxLinkLength)
            {
                return false;
            }
            return Uri.TryCreate(link.Trim(), UriKind.Absolute, out Uri? uri)
                   && uri.Scheme == Uri.UriSchemeHttps
                   && !string.IsNullOrEmpty(uri.Host)
                   && string.IsNullOrEmpty(uri.UserInfo);
        }

        /// <summary>Dosyanın ilk baytlarına bakarak gerçek türü bulur: ".jpg", ".png", ".webp" veya null.</summary>
        private static async Task<string?> DetectImageExtensionAsync(IFormFile file)
        {
            var header = new byte[12];
            int read = 0;
            await using (var stream = file.OpenReadStream())
            {
                while (read < header.Length)
                {
                    int n = await stream.ReadAsync(header.AsMemory(read, header.Length - read));
                    if (n == 0) break;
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
            }
            return null;
        }
    }
}
```

### A.3 `Services/TmdbClient.cs`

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

### A.4 `Services/PosterFetchService.cs`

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

### A.5 `ViewModels/PosterViewModels.cs`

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

### A.6 `Areas/Admin/Views/Films/PosterFetchResult.cshtml`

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

### A.7 `Areas/Admin/Controllers/FilmsController.cs`

```csharp
using Cinechive.Controllers;
using Cinechive.Data;
using Cinechive.Services;
using Cinechive.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;

namespace Cinechive.Areas.Admin.Controllers
{
    /// <summary>Film yönetimi: CRUD, çoklu tür (transaction), afiş yükleme/bağlantı, onay ekranlı silme.</summary>
    [Area("Admin")]
    [Authorize(Roles = "Admin")]
    public class FilmsController : BaseController
    {
        private readonly FilmRepository _films;
        private readonly DirectorRepository _directors;
        private readonly GenreRepository _genres;
        private readonly DiaryRepository _diary;
        private readonly PosterStorage _posters;
        private readonly TmdbClient _tmdb;

        public FilmsController(FilmRepository films, DirectorRepository directors, GenreRepository genres,
            DiaryRepository diary, PosterStorage posters, TmdbClient tmdb)
        {
            _films = films;
            _directors = directors;
            _genres = genres;
            _diary = diary;
            _posters = posters;
            _tmdb = tmdb;
        }

        /// <summary>
        /// (İsteğe bağlı) "Afişi TMDB'den bul": başlık + yıla göre afiş önerileri (JSON).
        /// Yalnızca sabit TMDB API adresine istek atılır; anahtar yoksa anlaşılır hata döner, form çalışmaya devam eder.
        /// </summary>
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
            if (string.IsNullOrEmpty(filter.Sort))
            {
                filter.Sort = "created_desc";
            }
            var vm = new FilmIndexViewModel
            {
                Filter = filter,
                Result = await _films.SearchAsync(filter),
                Genres = await _genres.GetAllAsync(),
                Directors = await _directors.GetAllAsync()
            };
            return View(vm);
        }

        public async Task<IActionResult> Details(int id)
        {
            var related = await _films.GetDeleteInfoAsync(id);
            if (related == null)
            {
                return NotFound();
            }
            var stats = await _films.GetStatsAsync(id);
            return View(new AdminFilmDetailViewModel
            {
                Film = related.Film,
                Related = related,
                AvgRating = stats.Avg,
                RecentLogs = await _diary.GetRecentForFilmAsync(id, 10)
            });
        }

        [HttpGet]
        public async Task<IActionResult> Create()
        {
            var vm = new FilmFormViewModel();
            await FillListsAsync(vm);
            return View(vm);
        }

        [HttpPost]
        [RequestSizeLimit(PosterStorage.MaxRequestBytes)]
        [RequestFormLimits(MultipartBodyLengthLimit = PosterStorage.MaxRequestBytes)]
        public async Task<IActionResult> Create(FilmFormViewModel model)
        {
            model.PosterUrl = null;
            await ValidateFilmAsync(model, null);
            await ValidatePosterInputAsync(model);
            if (!ModelState.IsValid)
            {
                await FillListsAsync(model);
                return View(model);
            }

            string? savedFile = await ApplyPosterChoiceAsync(model, existingPosterUrl: null);
            try
            {
                int id = await _films.CreateAsync(model);
                Success($"\"{model.Title}\" eklendi.");
                return RedirectToAction(nameof(Details), new { id });
            }
            catch (SqlException ex)
            {
                _posters.DeleteIfLocal(savedFile);   // kayıt olmadıysa yeni yüklenen dosya diskte sahipsiz kalmasın
                model.PosterUrl = null;
                ModelState.AddModelError(string.Empty, SqlHelper.ToUserMessage(ex));
                await FillListsAsync(model);
                return View(model);
            }
        }

        [HttpGet]
        public async Task<IActionResult> Edit(int id)
        {
            var film = await _films.GetByIdAsync(id);
            if (film == null)
            {
                return NotFound();
            }
            var vm = new FilmFormViewModel
            {
                FilmId = film.FilmId,
                Title = film.Title,
                OriginalTitle = film.OriginalTitle,
                ReleaseYear = film.ReleaseYear,
                DurationMinutes = film.DurationMinutes,
                Synopsis = film.Synopsis,
                PosterUrl = film.PosterUrl,
                DirectorId = film.DirectorId,
                SelectedGenreIds = film.Genres.Select(g => g.GenreId).ToList()
            };
            await FillListsAsync(vm);
            return View(vm);
        }

        [HttpPost]
        [RequestSizeLimit(PosterStorage.MaxRequestBytes)]
        [RequestFormLimits(MultipartBodyLengthLimit = PosterStorage.MaxRequestBytes)]
        public async Task<IActionResult> Edit(int id, FilmFormViewModel model)
        {
            var existing = await _films.GetByIdAsync(id);
            if (existing == null)
            {
                return NotFound();
            }
            model.FilmId = id;
            model.PosterUrl = existing.PosterUrl;   // mevcut afiş DB'den okunur; formdan gelen değere güvenilmez
            await ValidateFilmAsync(model, id);
            await ValidatePosterInputAsync(model);
            if (!ModelState.IsValid)
            {
                await FillListsAsync(model);
                return View(model);
            }

            string? savedFile = await ApplyPosterChoiceAsync(model, existing.PosterUrl);
            try
            {
                await _films.UpdateAsync(model);
            }
            catch (SqlException ex)
            {
                _posters.DeleteIfLocal(savedFile);
                model.PosterUrl = existing.PosterUrl;
                ModelState.AddModelError(string.Empty, SqlHelper.ToUserMessage(ex));
                await FillListsAsync(model);
                return View(model);
            }

            // Afiş değiştiyse/kaldırıldıysa eski yerel dosyayı (başka film kullanmıyorsa) diskten sil
            if (!string.Equals(existing.PosterUrl, model.PosterUrl, StringComparison.Ordinal))
            {
                await DeleteUnusedPosterAsync(existing.PosterUrl, id);
            }
            Success($"\"{model.Title}\" güncellendi.");
            return RedirectToAction(nameof(Details), new { id });
        }

        /// <summary>Silme ONAY ekranı: filme bağlı silinecek kayıt sayıları gösterilir.</summary>
        [HttpGet]
        public async Task<IActionResult> Delete(int id)
        {
            var info = await _films.GetDeleteInfoAsync(id);
            if (info == null)
            {
                return NotFound();
            }
            return View(info);
        }

        [HttpPost, ActionName("Delete")]
        public async Task<IActionResult> DeleteConfirmed(int id)
        {
            var film = await _films.GetByIdAsync(id);
            if (film == null)
            {
                return NotFound();
            }
            try
            {
                await _films.DeleteAsync(id);
                await DeleteUnusedPosterAsync(film.PosterUrl, id);
                Success($"\"{film.Title}\" ve ilişkili tüm kayıtları silindi.");
            }
            catch (SqlException ex)
            {
                Error(SqlHelper.ToUserMessage(ex));
            }
            return RedirectToAction(nameof(Index));
        }

        /// <summary>Sunucu tarafı ek doğrulamalar: en az bir tür, geçerli yönetmen/tür, mükerrer başlık+yıl.</summary>
        private async Task ValidateFilmAsync(FilmFormViewModel model, int? excludeId)
        {
            model.SelectedGenreIds ??= new List<int>();
            if (model.SelectedGenreIds.Count == 0)
            {
                ModelState.AddModelError(nameof(model.SelectedGenreIds), "En az bir tür seçiniz.");
            }
            else
            {
                var validGenreIds = (await _genres.GetAllAsync()).Select(g => g.GenreId).ToHashSet();
                if (model.SelectedGenreIds.Any(gid => !validGenreIds.Contains(gid)))
                {
                    ModelState.AddModelError(nameof(model.SelectedGenreIds), "Geçersiz tür seçimi.");
                }
            }
            if (model.DirectorId.HasValue && await _directors.GetByIdAsync(model.DirectorId.Value) == null)
            {
                ModelState.AddModelError(nameof(model.DirectorId), "Geçersiz yönetmen.");
            }
            if (ModelState.IsValid && model.ReleaseYear.HasValue
                && await _films.ExistsAsync(model.Title, model.ReleaseYear.Value, excludeId))
            {
                ModelState.AddModelError(nameof(model.Title), "Bu başlık ve yılda bir film zaten kayıtlı.");
            }
        }

        /// <summary>
        /// Afiş girdilerini doğrular (dosya: uzantı + boyut + imza; bağlantı: https Uri).
        /// Hatalar hem alanın altına (ModelState) hem de üstteki uyarıya (TempData) yazılır.
        /// </summary>
        private async Task ValidatePosterInputAsync(FilmFormViewModel model)
        {
            bool hasFile = model.PosterFile != null && model.PosterFile.Length > 0;
            bool hasLink = !string.IsNullOrWhiteSpace(model.PosterLink);

            if (hasFile && hasLink)
            {
                PosterError(nameof(model.PosterLink), "Afiş için dosya veya bağlantıdan yalnızca birini kullanın.");
                return;
            }
            if (hasFile)
            {
                string? error = await PosterStorage.ValidateUploadAsync(model.PosterFile!);
                if (error != null)
                {
                    PosterError(nameof(model.PosterFile), error);
                }
            }
            else if (hasLink && !PosterStorage.IsValidHttpsLink(model.PosterLink))
            {
                PosterError(nameof(model.PosterLink), "Geçersiz bağlantı. Yalnızca https:// ile başlayan geçerli bir adres girin.");
            }
        }

        private void PosterError(string field, string message)
        {
            ModelState.AddModelError(field, message);
            // Tarayıcılar güvenlik gereği seçilen dosyayı yeniden gösterilen formda tutmaz; kullanıcıyı uyar.
            Error(field == nameof(FilmFormViewModel.PosterFile)
                ? message + " Dosyayı yeniden seçmeniz gerekir."
                : message);
        }

        /// <summary>
        /// Doğrulama geçtikten sonra model.PosterUrl'in son değerini belirler.
        /// Öncelik: yeni dosya → yeni bağlantı → "kaldır" → mevcut afiş korunur.
        /// Yeni dosya kaydedildiyse yolunu döndürür (DB hatasında geri silmek için).
        /// </summary>
        private async Task<string?> ApplyPosterChoiceAsync(FilmFormViewModel model, string? existingPosterUrl)
        {
            if (model.PosterFile != null && model.PosterFile.Length > 0)
            {
                model.PosterUrl = await _posters.SaveAsync(model.PosterFile);
                return model.PosterUrl;
            }
            if (!string.IsNullOrWhiteSpace(model.PosterLink))
            {
                model.PosterUrl = model.PosterLink.Trim();
            }
            else if (model.RemovePoster)
            {
                model.PosterUrl = null;
            }
            else
            {
                model.PosterUrl = existingPosterUrl;
            }
            return null;
        }

        /// <summary>Eski afiş yerel dosyaysa ve başka hiçbir film aynı dosyayı kullanmıyorsa diskten siler.</summary>
        private async Task DeleteUnusedPosterAsync(string? posterUrl, int filmId)
        {
            if (!PosterStorage.TryGetLocalFileName(posterUrl, out _))
            {
                return;
            }
            if (await _films.CountOtherFilmsWithPosterAsync(posterUrl!, filmId) == 0)
            {
                _posters.DeleteIfLocal(posterUrl);
            }
        }

        private async Task FillListsAsync(FilmFormViewModel model)
        {
            model.Directors = await _directors.GetAllAsync();
            model.Genres = await _genres.GetAllAsync();
        }
    }
}
```

### A.8 `wwwroot/posters/.gitkeep`

Boş dosya; yalnızca klasörün projede ve zip'te kalmasını sağlar (uzantısız olduğu için web'den sunulmaz).

`README.md` de güncellendi (Varsayım 6, Güvenlik özeti, Teslim belgeleri, **13. Film afişleri**); metin olduğu için burada tekrarlanmadı.

---

## B. Değişen dosyalar (BUL/DEĞİŞTİR)

### B.1 `Program.cs`

**Değişiklik 1** — eski dosyada yaklaşık **satır 4**:

BUL:
```csharp
using Cinechive.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc;

```
DEĞİŞTİR:
```csharp
using Cinechive.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc;

```

**Değişiklik 2** — eski dosyada yaklaşık **satır 28**:

BUL:
```csharp
builder.Services.AddScoped<ListRepository>();
builder.Services.AddSingleton<PasswordHasher>();
builder.Services.AddScoped<DataSeeder>();

// Cookie Authentication (ASP.NET Core Identity KULLANILMIYOR)
builder.Services
```
DEĞİŞTİR:
```csharp
builder.Services.AddScoped<ListRepository>();
builder.Services.AddSingleton<PasswordHasher>();
builder.Services.AddScoped<DataSeeder>();
builder.Services.AddSingleton<PosterStorage>();
// TMDB afiş araması/indirmesi: anahtar "Tmdb:ApiKey" (User Secrets önerilir). Boşsa özellik kapalı kalır.
// RemoveAllLoggers: HttpClient'ın istek adresi/başlık logları kapatılır; api_key veya Bearer token log'a düşmez.
builder.Services.AddHttpClient<TmdbClient>().RemoveAllLoggers();
builder.Services.AddScoped<PosterFetchService>();

// Afiş yükleme sınırı: 2 MB dosya + form alanları için küçük pay (PosterStorage.MaxRequestBytes).
// Asıl 2 MB kontrolü PosterStorage.ValidateUploadAsync'te yapılır ve kullanıcıya mesaj gösterilir.
builder.Services.Configure<FormOptions>(options =>
{
    options.MultipartBodyLengthLimit = PosterStorage.MaxRequestBytes;
});
builder.WebHost.ConfigureKestrel(options =>
{
    options.Limits.MaxRequestBodySize = PosterStorage.MaxRequestBytes;
});

// Cookie Authentication (ASP.NET Core Identity KULLANILMIYOR)
builder.Services
```

### B.2 `appsettings.json`

**Değişiklik 1** — eski dosyada yaklaşık **satır 8**:

BUL:
```json
      "Microsoft.AspNetCore": "Warning"
    }
  },
  "AllowedHosts": "*"
}
```
DEĞİŞTİR:
```json
      "Microsoft.AspNetCore": "Warning"
    }
  },
  "AllowedHosts": "*",
  "Tmdb": {
    "ApiKey": ""
  }
}
```

### B.3 `Cinechive.csproj`

**Değişiklik 1** — eski dosyada yaklaşık **satır 1**:

BUL:
```xml
<Project Sdk="Microsoft.NET.Sdk.Web">

  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
  </PropertyGroup>

  <ItemGroup>
```
DEĞİŞTİR:
```xml
﻿<Project Sdk="Microsoft.NET.Sdk.Web">

  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <UserSecretsId>4441a4ff-8fc8-4d00-930d-9d938b173512</UserSecretsId>
  </PropertyGroup>

  <ItemGroup>
```

### B.4 `Database/01_schema.sql`

**Değişiklik 1** — eski dosyada yaklaşık **satır 81**:

BUL:
```sql
    ReleaseYear     SMALLINT          NOT NULL,
    DurationMinutes SMALLINT          NOT NULL,
    Synopsis        NVARCHAR(1000)    NULL,
    PosterUrl       NVARCHAR(300)     NULL,
    DirectorId      INT               NOT NULL,
    CreatedAt       DATETIME2(0)      NOT NULL CONSTRAINT DF_Films_CreatedAt DEFAULT (SYSDATETIME()),
    -- ON DELETE NO ACTION: filmi olan yönetmen silinemez (uygulama anlamlı mesaj gösterir)
```
DEĞİŞTİR:
```sql
    ReleaseYear     SMALLINT          NOT NULL,
    DurationMinutes SMALLINT          NOT NULL,
    Synopsis        NVARCHAR(1000)    NULL,
    PosterUrl       NVARCHAR(500)     NULL,
    DirectorId      INT               NOT NULL,
    CreatedAt       DATETIME2(0)      NOT NULL CONSTRAINT DF_Films_CreatedAt DEFAULT (SYSDATETIME()),
    -- ON DELETE NO ACTION: filmi olan yönetmen silinemez (uygulama anlamlı mesaj gösterir)
```

### B.5 `Database/00_full_setup.sql`

**Değişiklik 1** — eski dosyada yaklaşık **satır 86**:

BUL:
```sql
    ReleaseYear     SMALLINT          NOT NULL,
    DurationMinutes SMALLINT          NOT NULL,
    Synopsis        NVARCHAR(1000)    NULL,
    PosterUrl       NVARCHAR(300)     NULL,
    DirectorId      INT               NOT NULL,
    CreatedAt       DATETIME2(0)      NOT NULL CONSTRAINT DF_Films_CreatedAt DEFAULT (SYSDATETIME()),
    -- ON DELETE NO ACTION: filmi olan yönetmen silinemez (uygulama anlamlı mesaj gösterir)
```
DEĞİŞTİR:
```sql
    ReleaseYear     SMALLINT          NOT NULL,
    DurationMinutes SMALLINT          NOT NULL,
    Synopsis        NVARCHAR(1000)    NULL,
    PosterUrl       NVARCHAR(500)     NULL,
    DirectorId      INT               NOT NULL,
    CreatedAt       DATETIME2(0)      NOT NULL CONSTRAINT DF_Films_CreatedAt DEFAULT (SYSDATETIME()),
    -- ON DELETE NO ACTION: filmi olan yönetmen silinemez (uygulama anlamlı mesaj gösterir)
```

### B.6 `Models/DiaryLog.cs`

**Değişiklik 1** — eski dosyada yaklaşık **satır 9**:

BUL:
```csharp
        public int FilmId { get; set; }
        public string FilmTitle { get; set; } = string.Empty;
        public int ReleaseYear { get; set; }
        public DateTime WatchedDate { get; set; }
        public decimal Rating { get; set; }
        public string? ReviewText { get; set; }
```
DEĞİŞTİR:
```csharp
        public int FilmId { get; set; }
        public string FilmTitle { get; set; } = string.Empty;
        public int ReleaseYear { get; set; }
        public string? PosterUrl { get; set; }
        public DateTime WatchedDate { get; set; }
        public decimal Rating { get; set; }
        public string? ReviewText { get; set; }
```

### B.7 `Models/UserList.cs`

**Değişiklik 1** — eski dosyada yaklaşık **satır 20**:

BUL:
```csharp
        public int FilmId { get; set; }
        public string Title { get; set; } = string.Empty;
        public int ReleaseYear { get; set; }
        public string DirectorName { get; set; } = string.Empty;
        public int Position { get; set; }
    }
```
DEĞİŞTİR:
```csharp
        public int FilmId { get; set; }
        public string Title { get; set; } = string.Empty;
        public int ReleaseYear { get; set; }
        public string? PosterUrl { get; set; }
        public string DirectorName { get; set; } = string.Empty;
        public int Position { get; set; }
    }
```

### B.8 `ViewModels/FilmViewModels.cs`

**Değişiklik 1** — eski dosyada yaklaşık **satır 1**:

BUL:
```csharp
using System.ComponentModel.DataAnnotations;
using Cinechive.Models;

namespace Cinechive.ViewModels
{
```
DEĞİŞTİR:
```csharp
using System.ComponentModel.DataAnnotations;
using Cinechive.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace Cinechive.ViewModels
{
```

**Değişiklik 2** — eski dosyada yaklaşık **satır 29**:

BUL:
```csharp
        public decimal? AvgRating { get; set; }
        public int LogCount { get; set; }
        public DateTime CreatedAt { get; set; }
    }

    /// <summary>Watchlist / beğeni / liste ekranlarında kısa film satırı.</summary>
```
DEĞİŞTİR:
```csharp
        public decimal? AvgRating { get; set; }
        public int LogCount { get; set; }
        public DateTime CreatedAt { get; set; }
        public string? PosterUrl { get; set; }
    }

    /// <summary>Watchlist / beğeni / liste ekranlarında kısa film satırı.</summary>
```

**Değişiklik 3** — eski dosyada yaklaşık **satır 40**:

BUL:
```csharp
        public int DurationMinutes { get; set; }
        public string DirectorName { get; set; } = string.Empty;
        public DateTime AddedAt { get; set; }
    }

    public class FilmIndexViewModel
```
DEĞİŞTİR:
```csharp
        public int DurationMinutes { get; set; }
        public string DirectorName { get; set; } = string.Empty;
        public DateTime AddedAt { get; set; }
        public string? PosterUrl { get; set; }
    }

    public class FilmIndexViewModel
```

**Değişiklik 4** — eski dosyada yaklaşık **satır 95**:

BUL:
```csharp
        [Display(Name = "Özet")]
        public string? Synopsis { get; set; }

        [StringLength(300)]
        [Url(ErrorMessage = "Geçerli bir adres giriniz.")]
        [Display(Name = "Afiş Adresi (isteğe bağlı)")]
        public string? PosterUrl { get; set; }

        [Required(ErrorMessage = "Yönetmen seçiniz.")]
        [Display(Name = "Yönetmen")]
        public int? DirectorId { get; set; }
```
DEĞİŞTİR:
```csharp
        [Display(Name = "Özet")]
        public string? Synopsis { get; set; }

        /// <summary>
        /// Veri tabanına yazılacak son afiş yolu ("/posters/..." veya "https://...").
        /// Formdan BAĞLANMAZ (BindNever): değeri controller, mevcut kayıt + yükleme/bağlantı/kaldır seçimine göre belirler.
        /// </summary>
        [BindNever]
        public string? PosterUrl { get; set; }

        [StringLength(500, ErrorMessage = "Bağlantı en fazla 500 karakter olabilir.")]
        [Display(Name = "Afiş bağlantısı (https://)")]
        public string? PosterLink { get; set; }

        [Display(Name = "Afiş dosyası (.jpg, .jpeg, .png, .webp · en fazla 2 MB)")]
        public IFormFile? PosterFile { get; set; }

        [Display(Name = "Mevcut afişi kaldır")]
        public bool RemovePoster { get; set; }

        [Required(ErrorMessage = "Yönetmen seçiniz.")]
        [Display(Name = "Yönetmen")]
        public int? DirectorId { get; set; }
```

**Değişiklik 5** — eski dosyada yaklaşık **satır 133**:

BUL:
```csharp

namespace Cinechive.ViewModels
{
    /// <summary>CSS tabanlı afiş kutusu partial'ının modeli (gerçek afiş resmi kullanılmaz).</summary>
    public record PosterModel(string Title, int Year, string Size = "md");
}
```
DEĞİŞTİR:
```csharp

namespace Cinechive.ViewModels
{
    /// <summary>
    /// _FilmPoster partial'ının modeli. PosterUrl doluysa resim, boşsa veya resim yüklenemezse CSS afiş kutusu gösterilir.
    /// Size: "sm" (tablo küçük önizleme), "md" (kart ızgarası), "lg" (detay sayfası).
    /// </summary>
    public record FilmPosterModel(string Title, int Year, string? PosterUrl, string Size = "md");
}
```

### B.9 `ViewModels/DashboardViewModels.cs`

**Değişiklik 1** — eski dosyada yaklaşık **satır 30**:

BUL:
```csharp
        public int ReleaseYear { get; set; }
        public int LogCount { get; set; }
        public decimal? AvgRating { get; set; }
    }

    public class MonthCount
```
DEĞİŞTİR:
```csharp
        public int ReleaseYear { get; set; }
        public int LogCount { get; set; }
        public decimal? AvgRating { get; set; }
        public string? PosterUrl { get; set; }
    }

    public class MonthCount
```

### B.10 `Services/UiFormat.cs`

**Değişiklik 1** — eski dosyada yaklaşık **satır 46**:

BUL:
```csharp
            return Math.Abs(hash % 360);
        }

        public static string Initials(string text)
        {
            var parts = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
```
DEĞİŞTİR:
```csharp
            return Math.Abs(hash % 360);
        }

        /// <summary>
        /// Görünümde &lt;img src&gt; olarak kullanılabilecek afiş adresi; uygun değilse null (CSS kutusu gösterilir).
        /// Yalnızca wwwroot/posters altındaki yerel yollar ve https bağlantıları kabul edilir.
        /// </summary>
        public static string? SafePosterUrl(string? posterUrl)
        {
            if (string.IsNullOrWhiteSpace(posterUrl))
            {
                return null;
            }
            string url = posterUrl.Trim();
            if (PosterStorage.TryGetLocalFileName(url, out _))
            {
                return url;
            }
            return PosterStorage.IsValidHttpsLink(url) ? url : null;
        }

        public static string Initials(string text)
        {
            var parts = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
```

### B.11 `Data/FilmRepository.cs`

**Değişiklik 1** — eski dosyada yaklaşık **satır 52**:

BUL:
```csharp
INNER JOIN dbo.Directors d ON d.DirectorId = f.DirectorId" + FilmWhere;

            string pageSql = @"
SELECT f.FilmId, f.Title, f.OriginalTitle, f.ReleaseYear, f.DurationMinutes, f.CreatedAt,
       d.FullName AS DirectorName,
       s.AvgRating,
       ISNULL(s.LogCount, 0) AS LogCount,
```
DEĞİŞTİR:
```csharp
INNER JOIN dbo.Directors d ON d.DirectorId = f.DirectorId" + FilmWhere;

            string pageSql = @"
SELECT f.FilmId, f.Title, f.OriginalTitle, f.ReleaseYear, f.DurationMinutes, f.CreatedAt, f.PosterUrl,
       d.FullName AS DirectorName,
       s.AvgRating,
       ISNULL(s.LogCount, 0) AS LogCount,
```

**Değişiklik 2** — eski dosyada yaklaşık **satır 77**:

BUL:
```csharp
                CreatedAt = r.GetDate("CreatedAt"),
                DirectorName = r.GetStr("DirectorName"),
                AvgRating = r.GetDecOrNull("AvgRating"),
                LogCount = r.GetInt("LogCount"),
                GenreNames = r.GetStrOrNull("GenreNames")
            },
```
DEĞİŞTİR:
```csharp
                CreatedAt = r.GetDate("CreatedAt"),
                DirectorName = r.GetStr("DirectorName"),
                AvgRating = r.GetDecOrNull("AvgRating"),
                PosterUrl = r.GetStrOrNull("PosterUrl"),
                LogCount = r.GetInt("LogCount"),
                GenreNames = r.GetStrOrNull("GenreNames")
            },
```

**Değişiklik 3** — eski dosyada yaklaşık **satır 249**:

BUL:
```csharp
            cmd.Parameters.Add(DbHelper.P("@year", SqlDbType.SmallInt, model.ReleaseYear));
            cmd.Parameters.Add(DbHelper.P("@duration", SqlDbType.SmallInt, model.DurationMinutes));
            cmd.Parameters.Add(DbHelper.P("@synopsis", SqlDbType.NVarChar, string.IsNullOrWhiteSpace(model.Synopsis) ? null : model.Synopsis.Trim(), 1000));
            cmd.Parameters.Add(DbHelper.P("@posterUrl", SqlDbType.NVarChar, string.IsNullOrWhiteSpace(model.PosterUrl) ? null : model.PosterUrl.Trim(), 300));
            cmd.Parameters.Add(DbHelper.P("@directorId", SqlDbType.Int, model.DirectorId));
        }

```
DEĞİŞTİR:
```csharp
            cmd.Parameters.Add(DbHelper.P("@year", SqlDbType.SmallInt, model.ReleaseYear));
            cmd.Parameters.Add(DbHelper.P("@duration", SqlDbType.SmallInt, model.DurationMinutes));
            cmd.Parameters.Add(DbHelper.P("@synopsis", SqlDbType.NVarChar, string.IsNullOrWhiteSpace(model.Synopsis) ? null : model.Synopsis.Trim(), 1000));
            cmd.Parameters.Add(DbHelper.P("@posterUrl", SqlDbType.NVarChar, string.IsNullOrWhiteSpace(model.PosterUrl) ? null : model.PosterUrl.Trim(), 500));
            cmd.Parameters.Add(DbHelper.P("@directorId", SqlDbType.Int, model.DirectorId));
        }

```

**Değişiklik 4** — eski dosyada yaklaşık **satır 296**:

BUL:
```csharp
                DbHelper.P("@id", SqlDbType.Int, filmId));
        }

        /// <summary>Açılır listeler için tüm filmler (başlığa göre).</summary>
        public Task<List<FilmShortItem>> GetAllShortAsync()
        {
            const string sql = @"
SELECT f.FilmId, f.Title, f.ReleaseYear, f.DurationMinutes, d.FullName AS DirectorName, f.CreatedAt AS AddedAt
FROM dbo.Films f
INNER JOIN dbo.Directors d ON d.DirectorId = f.DirectorId
ORDER BY f.Title;";
```
DEĞİŞTİR:
```csharp
                DbHelper.P("@id", SqlDbType.Int, filmId));
        }

        /// <summary>Aynı afiş yolunu kullanan BAŞKA film sayısı (paylaşılan yerel dosya yanlışlıkla silinmesin).</summary>
        public Task<int> CountOtherFilmsWithPosterAsync(string posterUrl, int excludeFilmId)
        {
            return _db.ScalarAsync<int>(
                "SELECT COUNT(*) FROM dbo.Films WHERE PosterUrl = @url AND FilmId <> @id;",
                DbHelper.P("@url", SqlDbType.NVarChar, posterUrl, 500),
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
            const string sql = @"
SELECT f.FilmId, f.Title, f.ReleaseYear, f.DurationMinutes, f.PosterUrl, d.FullName AS DirectorName, f.CreatedAt AS AddedAt
FROM dbo.Films f
INNER JOIN dbo.Directors d ON d.DirectorId = f.DirectorId
ORDER BY f.Title;";
```

**Değişiklik 5** — eski dosyada yaklaşık **satır 314**:

BUL:
```csharp
            ReleaseYear = r.GetInt("ReleaseYear"),
            DurationMinutes = r.GetInt("DurationMinutes"),
            DirectorName = r.GetStr("DirectorName"),
            AddedAt = r.GetDate("AddedAt")
        };

        /// <summary>Ana sayfa için en çok loglanan filmler (TOP + GROUP BY).</summary>
        public Task<List<FilmListItem>> GetPopularAsync(int count)
        {
            const string sql = @"
SELECT TOP (@count) f.FilmId, f.Title, f.OriginalTitle, f.ReleaseYear, f.DurationMinutes, f.CreatedAt,
       d.FullName AS DirectorName,
       AVG(CAST(l.Rating AS DECIMAL(4,2))) AS AvgRating,
       COUNT(l.LogId) AS LogCount,
```
DEĞİŞTİR:
```csharp
            ReleaseYear = r.GetInt("ReleaseYear"),
            DurationMinutes = r.GetInt("DurationMinutes"),
            DirectorName = r.GetStr("DirectorName"),
            AddedAt = r.GetDate("AddedAt"),
            PosterUrl = r.GetStrOrNull("PosterUrl")
        };

        /// <summary>Ana sayfa için en çok loglanan filmler (TOP + GROUP BY).</summary>
        public Task<List<FilmListItem>> GetPopularAsync(int count)
        {
            const string sql = @"
SELECT TOP (@count) f.FilmId, f.Title, f.OriginalTitle, f.ReleaseYear, f.DurationMinutes, f.CreatedAt, f.PosterUrl,
       d.FullName AS DirectorName,
       AVG(CAST(l.Rating AS DECIMAL(4,2))) AS AvgRating,
       COUNT(l.LogId) AS LogCount,
```

**Değişiklik 6** — eski dosyada yaklaşık **satır 331**:

BUL:
```csharp
FROM dbo.Films f
INNER JOIN dbo.Directors d ON d.DirectorId = f.DirectorId
LEFT JOIN dbo.DiaryLogs l ON l.FilmId = f.FilmId
GROUP BY f.FilmId, f.Title, f.OriginalTitle, f.ReleaseYear, f.DurationMinutes, f.CreatedAt, d.FullName
ORDER BY COUNT(l.LogId) DESC, f.Title;";
            return _db.QueryAsync(sql, r => new FilmListItem
            {
```
DEĞİŞTİR:
```csharp
FROM dbo.Films f
INNER JOIN dbo.Directors d ON d.DirectorId = f.DirectorId
LEFT JOIN dbo.DiaryLogs l ON l.FilmId = f.FilmId
GROUP BY f.FilmId, f.Title, f.OriginalTitle, f.ReleaseYear, f.DurationMinutes, f.CreatedAt, f.PosterUrl, d.FullName
ORDER BY COUNT(l.LogId) DESC, f.Title;";
            return _db.QueryAsync(sql, r => new FilmListItem
            {
```

**Değişiklik 7** — eski dosyada yaklaşık **satır 343**:

BUL:
```csharp
                CreatedAt = r.GetDate("CreatedAt"),
                DirectorName = r.GetStr("DirectorName"),
                AvgRating = r.GetDecOrNull("AvgRating"),
                LogCount = r.GetInt("LogCount"),
                GenreNames = r.GetStrOrNull("GenreNames")
            }, DbHelper.P("@count", SqlDbType.Int, count));
```
DEĞİŞTİR:
```csharp
                CreatedAt = r.GetDate("CreatedAt"),
                DirectorName = r.GetStr("DirectorName"),
                AvgRating = r.GetDecOrNull("AvgRating"),
                PosterUrl = r.GetStrOrNull("PosterUrl"),
                LogCount = r.GetInt("LogCount"),
                GenreNames = r.GetStrOrNull("GenreNames")
            }, DbHelper.P("@count", SqlDbType.Int, count));
```

### B.12 `Data/DiaryRepository.cs`

**Değişiklik 1** — eski dosyada yaklaşık **satır 19**:

BUL:
```csharp
        }

        private const string SelectLog = @"
SELECT l.LogId, l.UserId, u.Username, l.FilmId, f.Title AS FilmTitle, f.ReleaseYear,
       l.WatchedDate, l.Rating, l.ReviewText, l.IsRewatch, l.ContainsSpoiler, l.CreatedAt, l.UpdatedAt
FROM dbo.DiaryLogs l
INNER JOIN dbo.Users u ON u.UserId = l.UserId
```
DEĞİŞTİR:
```csharp
        }

        private const string SelectLog = @"
SELECT l.LogId, l.UserId, u.Username, l.FilmId, f.Title AS FilmTitle, f.ReleaseYear, f.PosterUrl,
       l.WatchedDate, l.Rating, l.ReviewText, l.IsRewatch, l.ContainsSpoiler, l.CreatedAt, l.UpdatedAt
FROM dbo.DiaryLogs l
INNER JOIN dbo.Users u ON u.UserId = l.UserId
```

**Değişiklik 2** — eski dosyada yaklaşık **satır 33**:

BUL:
```csharp
            FilmId = r.GetInt("FilmId"),
            FilmTitle = r.GetStr("FilmTitle"),
            ReleaseYear = r.GetInt("ReleaseYear"),
            WatchedDate = r.GetDate("WatchedDate"),
            Rating = r.GetDec("Rating"),
            ReviewText = r.GetStrOrNull("ReviewText"),
```
DEĞİŞTİR:
```csharp
            FilmId = r.GetInt("FilmId"),
            FilmTitle = r.GetStr("FilmTitle"),
            ReleaseYear = r.GetInt("ReleaseYear"),
            PosterUrl = r.GetStrOrNull("PosterUrl"),
            WatchedDate = r.GetDate("WatchedDate"),
            Rating = r.GetDec("Rating"),
            ReviewText = r.GetStrOrNull("ReviewText"),
```

### B.13 `Data/StatsRepository.cs`

**Değişiklik 1** — eski dosyada yaklaşık **satır 47**:

BUL:
```csharp
        public Task<List<FilmStatItem>> GetUserTopRatedAsync(int userId, int count)
        {
            const string sql = @"
SELECT TOP (@count) f.FilmId, f.Title, f.ReleaseYear, COUNT(*) AS LogCount, MAX(l.Rating) AS AvgRating
FROM dbo.DiaryLogs l
INNER JOIN dbo.Films f ON f.FilmId = l.FilmId
WHERE l.UserId = @userId
GROUP BY f.FilmId, f.Title, f.ReleaseYear
ORDER BY MAX(l.Rating) DESC, MAX(l.WatchedDate) DESC;";
            return _db.QueryAsync(sql, MapFilmStat,
                DbHelper.P("@count", SqlDbType.Int, count),
```
DEĞİŞTİR:
```csharp
        public Task<List<FilmStatItem>> GetUserTopRatedAsync(int userId, int count)
        {
            const string sql = @"
SELECT TOP (@count) f.FilmId, f.Title, f.ReleaseYear, f.PosterUrl, COUNT(*) AS LogCount, MAX(l.Rating) AS AvgRating
FROM dbo.DiaryLogs l
INNER JOIN dbo.Films f ON f.FilmId = l.FilmId
WHERE l.UserId = @userId
GROUP BY f.FilmId, f.Title, f.ReleaseYear, f.PosterUrl
ORDER BY MAX(l.Rating) DESC, MAX(l.WatchedDate) DESC;";
            return _db.QueryAsync(sql, MapFilmStat,
                DbHelper.P("@count", SqlDbType.Int, count),
```

**Değişiklik 2** — eski dosyada yaklaşık **satır 78**:

BUL:
```csharp
            FilmId = r.GetInt("FilmId"),
            Title = r.GetStr("Title"),
            ReleaseYear = r.GetInt("ReleaseYear"),
            LogCount = r.GetInt("LogCount"),
            AvgRating = r.GetDecOrNull("AvgRating")
        };
```
DEĞİŞTİR:
```csharp
            FilmId = r.GetInt("FilmId"),
            Title = r.GetStr("Title"),
            ReleaseYear = r.GetInt("ReleaseYear"),
            PosterUrl = r.GetStrOrNull("PosterUrl"),
            LogCount = r.GetInt("LogCount"),
            AvgRating = r.GetDecOrNull("AvgRating")
        };
```

**Değişiklik 3** — eski dosyada yaklaşık **satır 131**:

BUL:
```csharp

            // En çok loglanan 5 film
            vm.TopLogged = await _db.QueryAsync(@"
SELECT TOP 5 f.FilmId, f.Title, f.ReleaseYear, COUNT(l.LogId) AS LogCount, AVG(CAST(l.Rating AS DECIMAL(4,2))) AS AvgRating
FROM dbo.Films f
INNER JOIN dbo.DiaryLogs l ON l.FilmId = f.FilmId
GROUP BY f.FilmId, f.Title, f.ReleaseYear
ORDER BY COUNT(l.LogId) DESC, f.Title;", MapFilmStat);

            // En yüksek ortalama puanlı 5 film (en az 1 log)
            vm.TopRated = await _db.QueryAsync(@"
SELECT TOP 5 f.FilmId, f.Title, f.ReleaseYear, COUNT(l.LogId) AS LogCount, AVG(CAST(l.Rating AS DECIMAL(4,2))) AS AvgRating
FROM dbo.Films f
INNER JOIN dbo.DiaryLogs l ON l.FilmId = f.FilmId
GROUP BY f.FilmId, f.Title, f.ReleaseYear
HAVING COUNT(l.LogId) >= 1
ORDER BY AVG(CAST(l.Rating AS DECIMAL(4,2))) DESC, COUNT(l.LogId) DESC, f.Title;", MapFilmStat);

```
DEĞİŞTİR:
```csharp

            // En çok loglanan 5 film
            vm.TopLogged = await _db.QueryAsync(@"
SELECT TOP 5 f.FilmId, f.Title, f.ReleaseYear, f.PosterUrl, COUNT(l.LogId) AS LogCount, AVG(CAST(l.Rating AS DECIMAL(4,2))) AS AvgRating
FROM dbo.Films f
INNER JOIN dbo.DiaryLogs l ON l.FilmId = f.FilmId
GROUP BY f.FilmId, f.Title, f.ReleaseYear, f.PosterUrl
ORDER BY COUNT(l.LogId) DESC, f.Title;", MapFilmStat);

            // En yüksek ortalama puanlı 5 film (en az 1 log)
            vm.TopRated = await _db.QueryAsync(@"
SELECT TOP 5 f.FilmId, f.Title, f.ReleaseYear, f.PosterUrl, COUNT(l.LogId) AS LogCount, AVG(CAST(l.Rating AS DECIMAL(4,2))) AS AvgRating
FROM dbo.Films f
INNER JOIN dbo.DiaryLogs l ON l.FilmId = f.FilmId
GROUP BY f.FilmId, f.Title, f.ReleaseYear, f.PosterUrl
HAVING COUNT(l.LogId) >= 1
ORDER BY AVG(CAST(l.Rating AS DECIMAL(4,2))) DESC, COUNT(l.LogId) DESC, f.Title;", MapFilmStat);

```

### B.14 `Data/LikeRepository.cs`

**Değişiklik 1** — eski dosyada yaklaşık **satır 45**:

BUL:
```csharp
            page = PagedResult<FilmShortItem>.NormalizePage(page);
            const string countSql = "SELECT COUNT(*) FROM dbo.FilmLikes WHERE UserId = @userId";
            const string pageSql = @"
SELECT f.FilmId, f.Title, f.ReleaseYear, f.DurationMinutes, d.FullName AS DirectorName, k.LikedAt AS AddedAt
FROM dbo.FilmLikes k
INNER JOIN dbo.Films f ON f.FilmId = k.FilmId
INNER JOIN dbo.Directors d ON d.DirectorId = f.DirectorId
```
DEĞİŞTİR:
```csharp
            page = PagedResult<FilmShortItem>.NormalizePage(page);
            const string countSql = "SELECT COUNT(*) FROM dbo.FilmLikes WHERE UserId = @userId";
            const string pageSql = @"
SELECT f.FilmId, f.Title, f.ReleaseYear, f.DurationMinutes, f.PosterUrl, d.FullName AS DirectorName, k.LikedAt AS AddedAt
FROM dbo.FilmLikes k
INNER JOIN dbo.Films f ON f.FilmId = k.FilmId
INNER JOIN dbo.Directors d ON d.DirectorId = f.DirectorId
```

### B.15 `Data/WatchlistRepository.cs`

**Değişiklik 1** — eski dosyada yaklaşık **satır 47**:

BUL:
```csharp
            page = PagedResult<FilmShortItem>.NormalizePage(page);
            const string countSql = "SELECT COUNT(*) FROM dbo.Watchlist WHERE UserId = @userId";
            const string pageSql = @"
SELECT f.FilmId, f.Title, f.ReleaseYear, f.DurationMinutes, d.FullName AS DirectorName, w.AddedAt
FROM dbo.Watchlist w
INNER JOIN dbo.Films f ON f.FilmId = w.FilmId
INNER JOIN dbo.Directors d ON d.DirectorId = f.DirectorId
```
DEĞİŞTİR:
```csharp
            page = PagedResult<FilmShortItem>.NormalizePage(page);
            const string countSql = "SELECT COUNT(*) FROM dbo.Watchlist WHERE UserId = @userId";
            const string pageSql = @"
SELECT f.FilmId, f.Title, f.ReleaseYear, f.DurationMinutes, f.PosterUrl, d.FullName AS DirectorName, w.AddedAt
FROM dbo.Watchlist w
INNER JOIN dbo.Films f ON f.FilmId = w.FilmId
INNER JOIN dbo.Directors d ON d.DirectorId = f.DirectorId
```

### B.16 `Data/ListRepository.cs`

**Değişiklik 1** — eski dosyada yaklaşık **satır 63**:

BUL:
```csharp
        public Task<List<ListItem>> GetItemsAsync(int listId)
        {
            const string sql = @"
SELECT li.ListId, li.FilmId, f.Title, f.ReleaseYear, d.FullName AS DirectorName, li.Position
FROM dbo.ListItems li
INNER JOIN dbo.Films f ON f.FilmId = li.FilmId
INNER JOIN dbo.Directors d ON d.DirectorId = f.DirectorId
```
DEĞİŞTİR:
```csharp
        public Task<List<ListItem>> GetItemsAsync(int listId)
        {
            const string sql = @"
SELECT li.ListId, li.FilmId, f.Title, f.ReleaseYear, f.PosterUrl, d.FullName AS DirectorName, li.Position
FROM dbo.ListItems li
INNER JOIN dbo.Films f ON f.FilmId = li.FilmId
INNER JOIN dbo.Directors d ON d.DirectorId = f.DirectorId
```

**Değişiklik 2** — eski dosyada yaklaşık **satır 75**:

BUL:
```csharp
                FilmId = r.GetInt("FilmId"),
                Title = r.GetStr("Title"),
                ReleaseYear = r.GetInt("ReleaseYear"),
                DirectorName = r.GetStr("DirectorName"),
                Position = r.GetInt("Position")
            }, DbHelper.P("@id", SqlDbType.Int, listId));
```
DEĞİŞTİR:
```csharp
                FilmId = r.GetInt("FilmId"),
                Title = r.GetStr("Title"),
                ReleaseYear = r.GetInt("ReleaseYear"),
                PosterUrl = r.GetStrOrNull("PosterUrl"),
                DirectorName = r.GetStr("DirectorName"),
                Position = r.GetInt("Position")
            }, DbHelper.P("@id", SqlDbType.Int, listId));
```

### B.17 `Views/Shared/_FilmCard.cshtml`

**Değişiklik 1** — eski dosyada yaklaşık **satır 1**:

BUL:
```cshtml
@model FilmListItem
<a class="film-card" asp-controller="Films" asp-action="Details" asp-route-id="@Model.FilmId" asp-area="">
    <partial name="_Poster" model='new PosterModel(Model.Title, Model.ReleaseYear)' />
    <div class="film-title text-truncate" title="@Model.Title">@Model.Title</div>
    <div class="film-meta text-truncate">@Model.ReleaseYear · @Model.DirectorName</div>
    <div class="film-meta d-flex align-items-center gap-2">
```
DEĞİŞTİR:
```cshtml
@model FilmListItem
<a class="film-card" asp-controller="Films" asp-action="Details" asp-route-id="@Model.FilmId" asp-area="">
    <partial name="_FilmPoster" model='new FilmPosterModel(Model.Title, Model.ReleaseYear, Model.PosterUrl)' />
    <div class="film-title text-truncate" title="@Model.Title">@Model.Title</div>
    <div class="film-meta text-truncate">@Model.ReleaseYear · @Model.DirectorName</div>
    <div class="film-meta d-flex align-items-center gap-2">
```

### B.18 `Views/Shared/_FilmShortTable.cshtml`

**Değişiklik 1** — eski dosyada yaklaşık **satır 24**:

BUL:
```cshtml
                    @foreach (var f in Model.Items)
                    {
                        <tr>
                            <td style="width: 60px"><a asp-controller="Films" asp-action="Details" asp-route-id="@f.FilmId"><partial name="_Poster" model='new PosterModel(f.Title, f.ReleaseYear, "sm")' /></a></td>
                            <td><a asp-controller="Films" asp-action="Details" asp-route-id="@f.FilmId" class="fw-bold">@f.Title</a> <span class="text-muted small">(@f.ReleaseYear)</span></td>
                            <td class="d-none d-sm-table-cell">@f.DirectorName</td>
                            <td class="d-none d-md-table-cell">@UiFormat.Duration(f.DurationMinutes)</td>
```
DEĞİŞTİR:
```cshtml
                    @foreach (var f in Model.Items)
                    {
                        <tr>
                            <td style="width: 60px"><a asp-controller="Films" asp-action="Details" asp-route-id="@f.FilmId"><partial name="_FilmPoster" model='new FilmPosterModel(f.Title, f.ReleaseYear, f.PosterUrl, "sm")' /></a></td>
                            <td><a asp-controller="Films" asp-action="Details" asp-route-id="@f.FilmId" class="fw-bold">@f.Title</a> <span class="text-muted small">(@f.ReleaseYear)</span></td>
                            <td class="d-none d-sm-table-cell">@f.DirectorName</td>
                            <td class="d-none d-md-table-cell">@UiFormat.Duration(f.DurationMinutes)</td>
```

### B.19 `Views/Shared/_Layout.cshtml`

**Değişiklik 1** — eski dosyada yaklaşık **satır 1**:

BUL:
```cshtml
@{
    bool isAuth = User.Identity?.IsAuthenticated == true;
    string controller = ViewContext.RouteData.Values["controller"]?.ToString() ?? "";
```
DEĞİŞTİR:
```cshtml
@inject TmdbClient Tmdb
@{
    bool isAuth = User.Identity?.IsAuthenticated == true;
    string controller = ViewContext.RouteData.Values["controller"]?.ToString() ?? "";
```

**Değişiklik 2** — eski dosyada yaklaşık **satır 79**:

BUL:
```cshtml
        <div class="container d-flex flex-wrap justify-content-between gap-2">
            <span>&copy; @DateTime.Now.Year Cinechive — sinema arşivin. Üniversite dönem ödevi.</span>
            <span>ASP.NET Core MVC · ADO.NET · MSSQL</span>
        </div>
    </footer>

```
DEĞİŞTİR:
```cshtml
        <div class="container d-flex flex-wrap justify-content-between gap-2">
            <span>&copy; @DateTime.Now.Year Cinechive — sinema arşivin. Üniversite dönem ödevi.</span>
            <span>ASP.NET Core MVC · ADO.NET · MSSQL</span>
            @if (Tmdb.IsConfigured)
            {
                <span class="w-100 small">@TmdbClient.Attribution</span>
            }
        </div>
    </footer>

```

### B.20 `Views/Shared/_DeleteModal.cshtml`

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

### B.21 `Views/Films/Details.cshtml`

**Değişiklik 1** — eski dosyada yaklaşık **satır 8**:

BUL:
```cshtml
}
<div class="row g-4">
    <div class="col-md-4 col-lg-3">
        <partial name="_Poster" model='new PosterModel(film.Title, film.ReleaseYear, "lg")' />
        @if (isAuth)
        {
            <div class="cc-card p-3 mt-3 d-grid gap-2">
```
DEĞİŞTİR:
```cshtml
}
<div class="row g-4">
    <div class="col-md-4 col-lg-3">
        <partial name="_FilmPoster" model='new FilmPosterModel(film.Title, film.ReleaseYear, film.PosterUrl, "lg")' />
        @if (isAuth)
        {
            <div class="cc-card p-3 mt-3 d-grid gap-2">
```

### B.22 `Views/Dashboard/Index.cshtml`

**Değişiklik 1** — eski dosyada yaklaşık **satır 56**:

BUL:
```cshtml
                    @foreach (var log in Model.RecentLogs)
                    {
                        <div class="d-flex align-items-center gap-3 py-2 border-bottom border-secondary-subtle">
                            <a asp-controller="Films" asp-action="Details" asp-route-id="@log.FilmId"><partial name="_Poster" model='new PosterModel(log.FilmTitle, log.ReleaseYear, "sm")' /></a>
                            <div class="flex-grow-1 min-w-0">
                                <a asp-controller="Films" asp-action="Details" asp-route-id="@log.FilmId" class="fw-bold text-reset">@log.FilmTitle</a>
                                <span class="text-muted small">(@log.ReleaseYear)</span>
```
DEĞİŞTİR:
```cshtml
                    @foreach (var log in Model.RecentLogs)
                    {
                        <div class="d-flex align-items-center gap-3 py-2 border-bottom border-secondary-subtle">
                            <a asp-controller="Films" asp-action="Details" asp-route-id="@log.FilmId"><partial name="_FilmPoster" model='new FilmPosterModel(log.FilmTitle, log.ReleaseYear, log.PosterUrl, "sm")' /></a>
                            <div class="flex-grow-1 min-w-0">
                                <a asp-controller="Films" asp-action="Details" asp-route-id="@log.FilmId" class="fw-bold text-reset">@log.FilmTitle</a>
                                <span class="text-muted small">(@log.ReleaseYear)</span>
```

**Değişiklik 2** — eski dosyada yaklaşık **satır 83**:

BUL:
```cshtml
                    <ol class="mb-0 ps-3">
                        @foreach (var f in Model.TopRated)
                        {
                            <li class="py-1 d-flex justify-content-between">
                                <a asp-controller="Films" asp-action="Details" asp-route-id="@f.FilmId">@f.Title <span class="text-muted small">(@f.ReleaseYear)</span></a>
                                <span class="text-orange fw-bold">@UiFormat.Rating(f.AvgRating)</span>
                            </li>
                        }
```
DEĞİŞTİR:
```cshtml
                    <ol class="mb-0 ps-3">
                        @foreach (var f in Model.TopRated)
                        {
                            <li class="py-1 d-flex align-items-center gap-2">
                                <a asp-controller="Films" asp-action="Details" asp-route-id="@f.FilmId"><partial name="_FilmPoster" model='new FilmPosterModel(f.Title, f.ReleaseYear, f.PosterUrl, "sm")' /></a>
                                <a class="flex-grow-1" asp-controller="Films" asp-action="Details" asp-route-id="@f.FilmId">@f.Title <span class="text-muted small">(@f.ReleaseYear)</span></a>
                                <span class="text-orange fw-bold">@UiFormat.Rating(f.AvgRating)</span>
                            </li>
                        }
```

### B.23 `Views/Diary/Index.cshtml`

**Değişiklik 1** — eski dosyada yaklaşık **satır 78**:

BUL:
```cshtml
                <thead>
                    <tr>
                        <th>Tarih</th>
                        <th>Film</th>
                        <th>Puan</th>
                        <th class="d-none d-md-table-cell">İnceleme</th>
```
DEĞİŞTİR:
```cshtml
                <thead>
                    <tr>
                        <th>Tarih</th>
                        <th style="width: 60px"></th>
                        <th>Film</th>
                        <th>Puan</th>
                        <th class="d-none d-md-table-cell">İnceleme</th>
```

**Değişiklik 2** — eski dosyada yaklaşık **satır 89**:

BUL:
```cshtml
                    {
                        <tr>
                            <td class="text-nowrap">@UiFormat.Date(log.WatchedDate)</td>
                            <td>
                                <a asp-controller="Films" asp-action="Details" asp-route-id="@log.FilmId" class="fw-bold">@log.FilmTitle</a>
                                <span class="text-muted small">(@log.ReleaseYear)</span>
```
DEĞİŞTİR:
```cshtml
                    {
                        <tr>
                            <td class="text-nowrap">@UiFormat.Date(log.WatchedDate)</td>
                            <td><a asp-controller="Films" asp-action="Details" asp-route-id="@log.FilmId"><partial name="_FilmPoster" model='new FilmPosterModel(log.FilmTitle, log.ReleaseYear, log.PosterUrl, "sm")' /></a></td>
                            <td>
                                <a asp-controller="Films" asp-action="Details" asp-route-id="@log.FilmId" class="fw-bold">@log.FilmTitle</a>
                                <span class="text-muted small">(@log.ReleaseYear)</span>
```

### B.24 `Views/Lists/Details.cshtml`

**Değişiklik 1** — eski dosyada yaklaşık **satır 56**:

BUL:
```cshtml
        {
            <div class="col">
                <a class="film-card" asp-controller="Films" asp-action="Details" asp-route-id="@item.FilmId">
                    <partial name="_Poster" model='new PosterModel(item.Title, item.ReleaseYear)' />
                    <div class="film-title text-truncate"><span class="text-accent">@item.Position.</span> @item.Title</div>
                    <div class="film-meta text-truncate">@item.ReleaseYear · @item.DirectorName</div>
                </a>
```
DEĞİŞTİR:
```cshtml
        {
            <div class="col">
                <a class="film-card" asp-controller="Films" asp-action="Details" asp-route-id="@item.FilmId">
                    <partial name="_FilmPoster" model='new FilmPosterModel(item.Title, item.ReleaseYear, item.PosterUrl)' />
                    <div class="film-title text-truncate"><span class="text-accent">@item.Position.</span> @item.Title</div>
                    <div class="film-meta text-truncate">@item.ReleaseYear · @item.DirectorName</div>
                </a>
```

### B.25 `Views/Members/Profile.cshtml`

**Değişiklik 1** — eski dosyada yaklaşık **satır 45**:

BUL:
```cshtml
                {
                    <div class="col">
                        <a asp-controller="Films" asp-action="Details" asp-route-id="@log.FilmId" title="@log.FilmTitle">
                            <partial name="_Poster" model='new PosterModel(log.FilmTitle, log.ReleaseYear)' />
                        </a>
                        <div class="text-center"><partial name="_Stars" model="(decimal?)log.Rating" /></div>
                    </div>
```
DEĞİŞTİR:
```cshtml
                {
                    <div class="col">
                        <a asp-controller="Films" asp-action="Details" asp-route-id="@log.FilmId" title="@log.FilmTitle">
                            <partial name="_FilmPoster" model='new FilmPosterModel(log.FilmTitle, log.ReleaseYear, log.PosterUrl)' />
                        </a>
                        <div class="text-center"><partial name="_Stars" model="(decimal?)log.Rating" /></div>
                    </div>
```

### B.26 `Areas/Admin/Views/Shared/_AdminLayout.cshtml`

**Değişiklik 1** — eski dosyada yaklaşık **satır 1**:

BUL:
```cshtml
@{
    string controller = ViewContext.RouteData.Values["controller"]?.ToString() ?? "";
    string Active(string c) => string.Equals(controller, c, StringComparison.OrdinalIgnoreCase) ? "active" : "";
```
DEĞİŞTİR:
```cshtml
@inject TmdbClient Tmdb
@{
    string controller = ViewContext.RouteData.Values["controller"]?.ToString() ?? "";
    string Active(string c) => string.Equals(controller, c, StringComparison.OrdinalIgnoreCase) ? "active" : "";
```

**Değişiklik 2** — eski dosyada yaklaşık **satır 45**:

BUL:
```cshtml
            <main class="admin-content">
                <partial name="_Alerts" />
                @RenderBody()
            </main>
        </div>
    </div>
```
DEĞİŞTİR:
```cshtml
            <main class="admin-content">
                <partial name="_Alerts" />
                @RenderBody()
                @if (Tmdb.IsConfigured)
                {
                    <footer class="small text-muted mt-4">@TmdbClient.Attribution</footer>
                }
            </main>
        </div>
    </div>
```

### B.27 `Areas/Admin/Views/Films/Index.cshtml`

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

**Değişiklik 3** — eski dosyada yaklaşık **satır 76**:

BUL:
```cshtml
    {
        <div class="table-responsive">
            <table class="table table-hover align-middle mb-0">
                <thead><tr><th>#</th><th>Film</th><th>Yıl</th><th>Yönetmen</th><th>Türler</th><th class="text-center">Log</th><th class="text-center">Ort.</th><th class="text-end">İşlemler</th></tr></thead>
                <tbody>
                    @foreach (var film in Model.Result.Items)
                    {
                        <tr>
                            <td class="text-muted small">@film.FilmId</td>
                            <td><a asp-action="Details" asp-route-id="@film.FilmId" class="fw-bold">@film.Title</a>@if (!string.IsNullOrEmpty(film.OriginalTitle) && film.OriginalTitle != film.Title) { <div class="small text-muted">@film.OriginalTitle</div> }</td>
                            <td>@film.ReleaseYear</td>
                            <td class="small">@film.DirectorName</td>
```
DEĞİŞTİR:
```cshtml
    {
        <div class="table-responsive">
            <table class="table table-hover align-middle mb-0">
                <thead><tr><th>#</th><th style="width: 60px">Afiş</th><th>Film</th><th>Yıl</th><th>Yönetmen</th><th>Türler</th><th class="text-center">Log</th><th class="text-center">Ort.</th><th class="text-end">İşlemler</th></tr></thead>
                <tbody>
                    @foreach (var film in Model.Result.Items)
                    {
                        <tr>
                            <td class="text-muted small">@film.FilmId</td>
                            <td><a asp-action="Details" asp-route-id="@film.FilmId"><partial name="_FilmPoster" model='new FilmPosterModel(film.Title, film.ReleaseYear, film.PosterUrl, "sm")' /></a></td>
                            <td><a asp-action="Details" asp-route-id="@film.FilmId" class="fw-bold">@film.Title</a>@if (!string.IsNullOrEmpty(film.OriginalTitle) && film.OriginalTitle != film.Title) { <div class="small text-muted">@film.OriginalTitle</div> }</td>
                            <td>@film.ReleaseYear</td>
                            <td class="small">@film.DirectorName</td>
```

### B.28 `Areas/Admin/Views/Films/Details.cshtml`

**Değişiklik 1** — eski dosyada yaklaşık **satır 5**:

BUL:
```cshtml
}
<div class="row g-4">
    <div class="col-md-3">
        <partial name="_Poster" model='new PosterModel(film.Title, film.ReleaseYear, "lg")' />
        <div class="d-grid gap-2 mt-3">
            <a class="btn btn-accent" asp-action="Edit" asp-route-id="@film.FilmId"><i class="bi bi-pencil"></i> Düzenle</a>
            <a class="btn btn-outline-danger" asp-action="Delete" asp-route-id="@film.FilmId"><i class="bi bi-trash"></i> Sil</a>
```
DEĞİŞTİR:
```cshtml
}
<div class="row g-4">
    <div class="col-md-3">
        <partial name="_FilmPoster" model='new FilmPosterModel(film.Title, film.ReleaseYear, film.PosterUrl, "lg")' />
        <div class="d-grid gap-2 mt-3">
            <a class="btn btn-accent" asp-action="Edit" asp-route-id="@film.FilmId"><i class="bi bi-pencil"></i> Düzenle</a>
            <a class="btn btn-outline-danger" asp-action="Delete" asp-route-id="@film.FilmId"><i class="bi bi-trash"></i> Sil</a>
```

**Değişiklik 2** — eski dosyada yaklaşık **satır 22**:

BUL:
```cshtml
            <dt class="col-sm-3">Süre</dt><dd class="col-sm-9">@film.DurationMinutes dk (@UiFormat.Duration(film.DurationMinutes))</dd>
            <dt class="col-sm-3">Türler</dt><dd class="col-sm-9">@foreach (var g in film.Genres) { <span class="genre-pill">@g.GenreName</span> }</dd>
            <dt class="col-sm-3">Özet</dt><dd class="col-sm-9">@(film.Synopsis ?? "—")</dd>
            <dt class="col-sm-3">Afiş adresi</dt><dd class="col-sm-9">@(film.PosterUrl ?? "— (CSS afiş kutusu kullanılıyor)")</dd>
            <dt class="col-sm-3">Eklenme</dt><dd class="col-sm-9">@UiFormat.DateTimeShort(film.CreatedAt)</dd>
        </dl>
        <div class="cc-section-title">İlişkili veriler</div>
```
DEĞİŞTİR:
```cshtml
            <dt class="col-sm-3">Süre</dt><dd class="col-sm-9">@film.DurationMinutes dk (@UiFormat.Duration(film.DurationMinutes))</dd>
            <dt class="col-sm-3">Türler</dt><dd class="col-sm-9">@foreach (var g in film.Genres) { <span class="genre-pill">@g.GenreName</span> }</dd>
            <dt class="col-sm-3">Özet</dt><dd class="col-sm-9">@(film.Synopsis ?? "—")</dd>
            <dt class="col-sm-3">Afiş</dt><dd class="col-sm-9 text-break">@(film.PosterUrl ?? "Yok (CSS afiş kutusu kullanılıyor)")</dd>
            <dt class="col-sm-3">Eklenme</dt><dd class="col-sm-9">@UiFormat.DateTimeShort(film.CreatedAt)</dd>
        </dl>
        <div class="cc-section-title">İlişkili veriler</div>
```

### B.29 `Areas/Admin/Views/Films/Create.cshtml`

**Değişiklik 1** — eski dosyada yaklaşık **satır 4**:

BUL:
```cshtml
}
<div class="cc-card p-4">
    <h2 class="h5 mb-3"><i class="bi bi-plus-circle text-accent"></i> Yeni film ekle</h2>
    <form asp-action="Create" method="post" novalidate>
        <partial name="_FilmForm" model="Model" />
        <div class="d-flex gap-2 mt-3">
            <button type="submit" class="btn btn-accent"><i class="bi bi-save"></i> Kaydet</button>
```
DEĞİŞTİR:
```cshtml
}
<div class="cc-card p-4">
    <h2 class="h5 mb-3"><i class="bi bi-plus-circle text-accent"></i> Yeni film ekle</h2>
    <form asp-action="Create" method="post" enctype="multipart/form-data" novalidate>
        <partial name="_FilmForm" model="Model" />
        <div class="d-flex gap-2 mt-3">
            <button type="submit" class="btn btn-accent"><i class="bi bi-save"></i> Kaydet</button>
```

### B.30 `Areas/Admin/Views/Films/Edit.cshtml`

**Değişiklik 1** — eski dosyada yaklaşık **satır 4**:

BUL:
```cshtml
}
<div class="cc-card p-4">
    <h2 class="h5 mb-3"><i class="bi bi-pencil-square text-accent"></i> "@Model.Title" filmini düzenle</h2>
    <form asp-action="Edit" asp-route-id="@Model.FilmId" method="post" novalidate>
        <input type="hidden" asp-for="FilmId" />
        <partial name="_FilmForm" model="Model" />
        <div class="d-flex gap-2 mt-3">
```
DEĞİŞTİR:
```cshtml
}
<div class="cc-card p-4">
    <h2 class="h5 mb-3"><i class="bi bi-pencil-square text-accent"></i> "@Model.Title" filmini düzenle</h2>
    <form asp-action="Edit" asp-route-id="@Model.FilmId" method="post" enctype="multipart/form-data" novalidate>
        <input type="hidden" asp-for="FilmId" />
        <partial name="_FilmForm" model="Model" />
        <div class="d-flex gap-2 mt-3">
```

### B.31 `Areas/Admin/Views/Films/_FilmForm.cshtml`

**Değişiklik 1** — eski dosyada yaklaşık **satır 1**:

BUL:
```cshtml
@model FilmFormViewModel
<div asp-validation-summary="ModelOnly" class="alert alert-danger py-2"></div>
<div class="row g-3">
    <div class="col-md-6">
```
DEĞİŞTİR:
```cshtml
@model FilmFormViewModel
@inject TmdbClient Tmdb
<div asp-validation-summary="ModelOnly" class="alert alert-danger py-2"></div>
<div class="row g-3">
    <div class="col-md-6">
```

**Değişiklik 2** — eski dosyada yaklaşık **satır 52**:

BUL:
```cshtml
        <span asp-validation-for="Synopsis"></span>
    </div>
    <div class="col-12">
        <label asp-for="PosterUrl" class="form-label"></label>
        <input asp-for="PosterUrl" class="form-control" placeholder="https://... (boş bırakılırsa CSS afiş kutusu gösterilir)" />
        <span asp-validation-for="PosterUrl"></span>
    </div>
</div>
```
DEĞİŞTİR:
```cshtml
        <span asp-validation-for="Synopsis"></span>
    </div>
    <div class="col-12">
        <label class="form-label">Afiş (isteğe bağlı)</label>
        <div class="cc-card p-3">
            <div class="row g-3">
                <div class="col-4 col-sm-3 col-lg-2">
                    <partial name="_FilmPoster" model='new FilmPosterModel(string.IsNullOrWhiteSpace(Model.Title) ? "Yeni film" : Model.Title, Model.ReleaseYear ?? DateTime.Today.Year, Model.PosterUrl)' />
                    <div class="form-text text-center">@(string.IsNullOrEmpty(Model.PosterUrl) ? "Afiş yok" : "Mevcut afiş")</div>
                </div>
                <div class="col">
                    <div class="mb-3">
                        <label asp-for="PosterFile" class="form-label small"></label>
                        <input asp-for="PosterFile" class="form-control" accept=".jpg,.jpeg,.png,.webp,image/jpeg,image/png,image/webp"
                               data-max-bytes="@PosterStorage.MaxFileBytes" data-allowed-ext=".jpg,.jpeg,.png,.webp" />
                        <div class="field-validation-error small" data-file-error></div>
                        <span asp-validation-for="PosterFile"></span>
                    </div>
                    <div class="mb-2">
                        <label asp-for="PosterLink" class="form-label small"></label>
                        <input asp-for="PosterLink" type="url" class="form-control" placeholder="https://..." maxlength="500" />
                        <span asp-validation-for="PosterLink"></span>
                        <div class="form-text">Sunucu bu adrese istek atmaz; resim yalnızca tarayıcıda gösterilir. Dosya veya bağlantıdan yalnızca birini kullanın.</div>
                    </div>
                    @if (Tmdb.IsConfigured)
                    {
                        <div class="mb-2">
                            <button type="button" class="btn btn-sm btn-outline-info" data-tmdb-search="@Url.Action("TmdbSearch")">
                                <i class="bi bi-search"></i> Afişi TMDB'den bul
                            </button>
                            <span class="small text-muted ms-2" data-tmdb-status></span>
                            <div class="d-flex flex-wrap gap-2 mt-2" data-tmdb-results></div>
                        </div>
                    }
                    else
                    {
                        <div class="form-text mb-2"><i class="bi bi-info-circle"></i> TMDB araması kapalı (API anahtarı ayarlanmamış). Dosya yükleme ve bağlantı seçenekleri çalışır.</div>
                    }
                    @if (!string.IsNullOrEmpty(Model.PosterUrl))
                    {
                        <div class="small text-muted text-break mb-2">Şu anki afiş: @Model.PosterUrl</div>
                        <div class="form-check">
                            <input asp-for="RemovePoster" class="form-check-input" />
                            <label asp-for="RemovePoster" class="form-check-label"></label>
                        </div>
                    }
                    <div class="form-text">Yeni dosya veya bağlantı girilmezse mevcut afiş korunur.</div>
                </div>
            </div>
        </div>
    </div>
</div>
```

### B.32 `wwwroot/css/site.css`

**Değişiklik 1** — eski dosyada yaklaşık **satır 90**:

BUL:
```css
.poster-lg { max-width: 300px; margin: 0 auto; }
.poster-lg .poster-title { font-size: 1.4rem; }
a:hover > .poster, .film-card:hover .poster { transform: translateY(-3px); box-shadow: 0 10px 24px rgba(0, 0, 0, .5); outline: 2px solid var(--cc-accent); }

/* ---------- Film kartı ---------- */
.film-card { color: var(--cc-text); display: block; }
```
DEĞİŞTİR:
```css
.poster-lg { max-width: 300px; margin: 0 auto; }
.poster-lg .poster-title { font-size: 1.4rem; }
a:hover > .poster, .film-card:hover .poster { transform: translateY(-3px); box-shadow: 0 10px 24px rgba(0, 0, 0, .5); outline: 2px solid var(--cc-accent); }
/* Gerçek afiş: 2:3 kutuyu tamamen kaplar. Yüklenemezse onerror <img>'yi kaldırır, .has-img sınıfı düşer ve CSS kutusu görünür. */
.poster .poster-img { position: absolute; inset: 0; width: 100%; height: 100%; object-fit: cover; display: block; }
.poster.has-img::before, .poster.has-img .poster-title, .poster.has-img .poster-year { display: none; }

/* ---------- Film kartı ---------- */
.film-card { color: var(--cc-text); display: block; }
```

### B.33 `wwwroot/js/site.js`

**Değişiklik 1** — eski dosyada yaklaşık **satır 59**:

BUL:
```javascript
        paint(current());
    });
})();
```
DEĞİŞTİR:
```javascript
        paint(current());
    });
})();

// Afiş dosyası seçilince tarayıcıda ön kontrol: uzantı ve 2 MB sınırı.
// Asıl kontrol sunucuda yapılır (imza dahil); bu yalnızca büyük dosyanın boşuna gönderilmesini önler.
(function () {
    document.querySelectorAll('input[type=file][data-max-bytes]').forEach(function (input) {
        var errorBox = input.parentElement.querySelector('[data-file-error]');
        var maxBytes = parseInt(input.getAttribute('data-max-bytes'), 10);
        var allowed = (input.getAttribute('data-allowed-ext') || '').split(',');
        input.addEventListener('change', function () {
            var file = input.files && input.files[0];
            var message = '';
            if (file) {
                var dot = file.name.lastIndexOf('.');
                var ext = dot >= 0 ? file.name.substring(dot).toLowerCase() : '';
                if (allowed.indexOf(ext) < 0) {
                    message = 'Geçersiz dosya türü. Yalnızca .jpg, .jpeg, .png veya .webp yükleyebilirsiniz.';
                } else if (file.size > maxBytes) {
                    message = 'Dosya 2 MB\'tan büyük. Daha küçük bir dosya seçin.';
                }
            }
            if (message) {
                input.value = '';
            }
            if (errorBox) {
                errorBox.textContent = message;
            }
        });
    });
})();
// (İsteğe bağlı) "Afişi TMDB'den bul": sonuçları küçük resimler olarak gösterir; seçilen afişin adresi bağlantı alanına yazılır.
// Sonuçlar DOM API ile oluşturulur (innerHTML yok); yalnızca https://image.tmdb.org adresleri kabul edilir.
(function () {
    var button = document.querySelector('[data-tmdb-search]');
    if (!button) return;
    var form = button.closest('form');
    var status = form.querySelector('[data-tmdb-status]');
    var results = form.querySelector('[data-tmdb-results]');
    var linkInput = form.querySelector('input[name="PosterLink"]');
    var fileInput = form.querySelector('input[name="PosterFile"]');
    var imageHost = 'https://image.tmdb.org/';

    button.addEventListener('click', function () {
        var title = (form.querySelector('input[name="Title"]') || {}).value || '';
        var year = (form.querySelector('input[name="ReleaseYear"]') || {}).value || '';
        results.textContent = '';
        if (!title.trim()) { status.textContent = 'Önce film adını girin.'; return; }
        status.textContent = 'Aranıyor...';
        button.disabled = true;
        var url = button.getAttribute('data-tmdb-search') + '?title=' + encodeURIComponent(title) + '&year=' + encodeURIComponent(year);
        fetch(url, { headers: { 'Accept': 'application/json' }, credentials: 'same-origin' })
            .then(function (r) { return r.json(); })
            .then(function (data) {
                if (!data.ok) { status.textContent = data.error || 'Arama başarısız.'; return; }
                if (!data.options.length) { status.textContent = 'Afişli sonuç bulunamadı.'; return; }
                status.textContent = 'Bir afiş seçin:';
                data.options.forEach(function (o) {
                    if (o.posterUrl.indexOf(imageHost) !== 0 || o.thumbUrl.indexOf(imageHost) !== 0) return;
                    var b = document.createElement('button');
                    b.type = 'button';
                    b.className = 'btn btn-sm btn-outline-secondary p-1 tmdb-option';
                    b.title = o.title + (o.year ? ' (' + o.year + ')' : '');
                    var img = document.createElement('img');
                    img.src = o.thumbUrl;
                    img.alt = b.title + ' afişi';
                    img.loading = 'lazy';
                    img.width = 70;
                    img.onerror = function () { b.remove(); };
                    var cap = document.createElement('div');
                    cap.className = 'small text-truncate';
                    cap.style.maxWidth = '70px';
                    cap.textContent = o.year || '';
                    b.appendChild(img);
                    b.appendChild(cap);
                    b.addEventListener('click', function () {
                        linkInput.value = o.posterUrl;
                        if (fileInput) fileInput.value = '';
                        results.querySelectorAll('.tmdb-option').forEach(function (x) { x.classList.remove('active'); });
                        b.classList.add('active');
                        status.textContent = 'Seçildi. Kaydetmek için formu gönderin.';
                    });
                    results.appendChild(b);
                });
            })
            .catch(function () { status.textContent = 'TMDB araması yapılamadı.'; })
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

## C. `wwwroot/posters` klasörü

- Klasör projede hazır (`wwwroot/posters/.gitkeep`). ASP.NET Core `wwwroot` altındaki her dosyayı otomatik içerir ve `/posters/...` adresinden sunar; ek bir işlem gerekmez.
- Afiş dosyalarını uygulama yazar (admin yüklemesi veya TMDB indirmesi), adları rastgele GUID olur. **Elle dosya kopyalamak, dosya adı listesi hazırlamak veya SQL çalıştırmak gerekmez.** Eski `03_poster_paths.sql` kaldırıldı.
- Veri tabanında `/posters/...` yolu olup dosyası diskte olmayan filmler sitede CSS kutusuyla görünür. "Eksik afişleri TMDB'den getir" bu filmleri bulup düzeltir.
- Teslim klasörüne kopyalarken `wwwroot/posters` içindeki afişler de gider.

---

## D. Güvenlik kontrol listesi

| Kontrol | Nerede | Durum |
|---|---|---|
| Uzantı beyaz listesi (.jpg .jpeg .png .webp) | `PosterStorage.ValidateUploadAsync` + tarayıcıda `site.js` ön kontrolü | ✔ |
| Boyut sınırı 2 MB | Yükleme: `file.Length`; sunucu: `FormOptions`, Kestrel `MaxRequestBodySize`, `[RequestSizeLimit]`/`[RequestFormLimits]` = 2,5 MB. TMDB indirmesi: `Content-Length` ve okunan bayt 2 MB'ı geçerse durur | ✔ (3 MB'lık sahte afiş reddedildi) |
| İmza (magic bytes) kontrolü | JPEG `FF D8 FF`, PNG `89 50 4E 47 0D 0A 1A 0A`, WEBP `RIFF....WEBP` — yüklemede ve TMDB indirmesinde | ✔ (HTML içerikli sahte afiş reddedildi) |
| Content-Type'a güvenilmez | Kullanılmıyor | ✔ |
| Rastgele GUID dosya adı | `Guid.NewGuid().ToString("N")` + imzadan gelen uzantı, `FileMode.CreateNew` | ✔ |
| Path traversal yok | Kullanıcı dosya adı kullanılmaz; yerel yollar `^[A-Za-z0-9][A-Za-z0-9_-]*\.(jpg|jpeg|png|webp)$` kalıbına uymalı ve `GetFullPath` sonucu `wwwroot/posters` içinde kalmalı (varlık kontrolü ve silme için) | ✔ (`/posters/../../appsettings.json` işlenip zararsızca değiştirildi, klasör dışında hiçbir şeye dokunulmadı) |
| URL şema kontrolü | `Uri.TryCreate(Absolute)` + `https` + host + kullanıcı bilgisi yok + ≤500 karakter | ✔ |
| SSRF yok / sabit hostlar | Sunucu yalnızca `api.themoviedb.org` ve `image.tmdb.org`'a istek atar; host ve yol sabittir, kullanıcıdan yalnızca sorgu metni alınır, `poster_path` kalıpla doğrulanır; admin'in girdiği afiş bağlantılarına sunucu istek atmaz | ✔ (testte 111 isteğin hepsi bu iki hosta gitti) |
| Kimlik bilgisi sızmaz | Anahtar yalnızca API isteklerine eklenir (resim isteklerine eklenmez); ekranda yalnızca kimlik *türü* gösterilir; `AddHttpClient<TmdbClient>().RemoveAllLoggers()` ile istek adresi logları kapalı | ✔ (sunucu logunda anahtar aranarak doğrulandı) |
| Zaman aşımı / bekleme | Her istek 10 sn; istekler arası 300 ms; aynı anda tek toplu işlem | ✔ |
| Silmede paylaşılan dosya korunur | Başka film aynı yolu kullanıyorsa dosya silinmez | ✔ |
| Antiforgery + yetki | Global `AutoValidateAntiforgeryToken`; Admin controller `[Authorize(Roles="Admin")]`; test/getir yalnızca POST | ✔ (token'sız POST → 400) |
| `PosterUrl` formdan bağlanamaz | `[BindNever]`; mevcut değer DB'den okunur | ✔ |

---

## E. Kontrol sonuçları

**Afiş görünümü:** Afiş varsa resim gösteriliyor. Afiş yoksa CSS kutusu çıkıyor. Kırık adreste satır içi `onerror` resmi kaldırıyor ve CSS kutusu görünüyor, kırık ikon kalmıyor. Mobil, tablet ve masaüstünde oran 2:3 ölçüldü.

**Toplu TMDB işlemi (sahte TMDB ile, 42 film):**

| Senaryo | Sonuç |
|---|---|
| `/posters/...` yolu var, dosya yok | İşlendi, yeni afiş indirildi |
| `/posters/...` yolu var, dosya var | "Eksik" modunda atlandı; "Tümünü yeniden getir"de yenilendi ve eski dosya silindi |
| `https://...` dış afiş | Her iki modda da dokunulmadı |
| Aynı ad farklı yıl (daha çok oy), aynı yıl farklı ad (daha çok oy), aynı ad ve yıl az oy | Hiçbiri seçilmedi; doğru aday seçildi |
| Sonuç yok / yıl tutmuyor / afiş yok / resim değil / 3 MB | Bulunamayanlar listesinde nedeniyle gösterildi, afiş boş kaldı |
| Kırık yerel yol + TMDB'de bulunamadı | Yol temizlendi (NULL), CSS kutusu |
| API Key (32 karakter) | `api_key` parametresi kullanıldı |
| Read Access Token (`eyJ...`) | `Authorization: Bearer` kullanıldı |
| Biçimi tanınmayan anahtar | Ağa çıkılmadan durduruldu, gerçek sebep gösterildi |
| Gerçek TMDB + geçersiz anahtar | "TMDB 401 döndürdü: anahtar reddedildi. Kullanılan kimlik türü: API Key" |

**Bu turda bulunan eski hata:** Ortak onay penceresinin (`_DeleteModal`) formunda antiforgery token yoktu. Bu yüzden onay penceresiyle yapılan bütün işlemler (log silme, listeden çıkarma, admin silmeleri) 400 veriyordu. `asp-antiforgery="true"` eklendi; günlükten log silme ve "Tümünü yeniden getir" gerçek tıklamayla denendi, çalışıyor.

---

## F. Test adımları

Ayrıntılı TMDB adımları `TMDB_OTOMATIK_AFIS.md` içinde. Kısa liste:

1. `/Films` → afişi olmayan filmler renkli CSS kutusu, kutuda başlık ve yıl.
2. Admin > Filmler > bir filmi düzenle → .jpg/.png/.webp yükle → detayda afiş; `wwwroot/posters` içinde 32 karakterlik GUID adlı dosya.
3. Aynı filme başka resim yükle → eski GUID dosyası silinir. "Mevcut afişi kaldır" → CSS kutusu.
4. `.txt` dosyasını `deneme.jpg` yapıp yükle → "Geçersiz dosya türü..."; 2 MB üstü dosya seç → seçer seçmez "Dosya 2 MB'tan büyük".
5. Bağlantı alanına `http://...` → "Geçersiz bağlantı"; geçerli `https://` resim adresi → afiş görünür.
6. Film sil (onay ekranı) → yerel afiş dosyası silinir.
7. Günlüğüm > bir logda **Sil** → onay penceresi → **Evet, sil** → "Günlük kaydı silindi." (onay penceresi düzeltmesinin testi).
8. TMDB adımları için `TMDB_OTOMATIK_AFIS.md` → "Test adımları".
