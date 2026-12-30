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
