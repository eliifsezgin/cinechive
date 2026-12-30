# Cinechive — Film Loglama Sitesi

**Cinechive** (cine + archive = sinema arşivi), kullanıcıların izledikleri filmleri günlüğe kaydettiği, yarım yıldızla puanladığı, inceleme yazdığı, izlenecekler listesi ve özel listeler tuttuğu bir film loglama sitesidir. Üniversite "İnternet Programcılığı" dönem ödevi olarak geliştirilmiştir.

> **Not:** Ödev şartnamesi "ASP.NET MVC" der. Bu proje **ASP.NET Core MVC (modern ASP.NET MVC)** ile yazılmıştır. Model / View / Controller yapıları açıkça ayrıdır.

---

## 1. Kullanılan teknolojiler

| Katman | Teknoloji |
|---|---|
| Web çatısı | ASP.NET Core MVC, .NET 10 (`net10.0`, SDK 10.0.201) |
| Dil | C# |
| Veri tabanı | Microsoft SQL Server — LocalDB (`(localdb)\MSSQLLocalDB`) |
| Veri erişimi | **Yalnızca ADO.NET** — `Microsoft.Data.SqlClient` (`SqlConnection`, `SqlCommand`, `SqlDataReader`, `SqlParameter`, `SqlTransaction`) |
| Kimlik doğrulama | Cookie Authentication (ASP.NET Core Identity **kullanılmadı**) |
| Şifreleme | PBKDF2 (SHA-256, 100.000 iterasyon, 16 bayt salt) + `CryptographicOperations.FixedTimeEquals` |
| Arayüz | Bootstrap 5 (koyu tema), Bootstrap Icons (CDN), jQuery Validation Unobtrusive |
| Editör | Visual Studio 2026 |
| DB yönetimi | SQL Server Management Studio (SSMS) 22 |

**Projede Entity Framework, EF Core, ASP.NET Core Identity, Dapper veya başka bir ORM YOKTUR.** `Cinechive.csproj` yalnızca şu NuGet paketlerini içerir:

- `Microsoft.Data.SqlClient` — ADO.NET sağlayıcısı
- `Microsoft.Bcl.Cryptography` — SqlClient'in getirdiği eski sürümde bilinen bir güvenlik açığı olduğu için güncel sürüm açıkça eklendi (ORM değildir)

---

## 2. Gereksinimler

1. Windows + **.NET SDK 10.0.201** (`dotnet --list-sdks` ile kontrol edin)
2. **SQL Server LocalDB** (Visual Studio ile birlikte gelir; `sqllocaldb info` komutu `MSSQLLocalDB` göstermeli)
3. **SSMS 22**
4. Bootstrap Icons CDN'den yüklendiği için ikonların görünmesi için internet bağlantısı (ikonlar yüklenmese de site çalışır)

---

## 3. Veri tabanı kurulumu (SSMS 22 ile adım adım)

1. **SSMS 22**'yi açın.
2. *Connect to Server* penceresinde:
   - **Server type:** Database Engine
   - **Server name:** `(localdb)\MSSQLLocalDB`
   - **Authentication:** Windows Authentication
   - **Encryption:** *Optional* seçin veya *Trust server certificate* kutusunu işaretleyin
   - **Connect**'e tıklayın.
3. Menüden **File → Open → File...** ile `Database/00_full_setup.sql` dosyasını açın.
4. Araç çubuğundaki **Execute** düğmesine (veya **F5**) basın. Script şunları yapar:
   - `Cinechive` veri tabanı yoksa oluşturur,
   - 11 tabloyu (varsa silip) yeniden oluşturur,
   - örnek verileri yükler ve sonunda tablo başına kayıt sayılarını listeler.
5. Sol taraftaki **Object Explorer**'da **Databases** üzerine sağ tıklayıp **Refresh** deyin; `Cinechive` veri tabanı ve tabloları görünür.
6. Verileri görmek için bir tabloya sağ tıklayıp **Select Top 1000 Rows** seçin.

Alternatif: Önce `Database/01_schema.sql`, sonra `Database/02_seed.sql` ayrı ayrı çalıştırılabilir. `02_seed.sql` tek başına tekrar çalıştırıldığında verileri sıfırlayıp yeniden yükler.

> Scriptler **tekrar çalıştırılabilir**: `IF DB_ID(...) IS NULL`, `IF OBJECT_ID(...) IS NOT NULL DROP TABLE` ve seed başındaki `DELETE` + koşullu `DBCC CHECKIDENT` sayesinde her çalıştırmada aynı temiz duruma döner. **Dikkat:** mevcut veriler silinir.

Komut satırından kurmak isterseniz (isteğe bağlı):

```powershell
sqlcmd -S "(localdb)\MSSQLLocalDB" -E -f 65001 -i Database\00_full_setup.sql
```

---

## 4. Connection string

`appsettings.json`:

```json
"ConnectionStrings": {
  "CinechiveDb": "Server=(localdb)\\MSSQLLocalDB;Database=Cinechive;Trusted_Connection=True;TrustServerCertificate=True;"
}
```

- JSON içinde ters eğik çizgi çift yazılır (`\\`).
- `Microsoft.Data.SqlClient`'in güncel sürümlerinde şifreleme varsayılan olarak zorunlu olduğu için `TrustServerCertificate=True` eklenmiştir.
- Connection string kodda sabit yazılmaz; `DbHelper` sınıfı onu `IConfiguration` üzerinden **Dependency Injection** ile alır.

---

## 5. Çalıştırma

**Visual Studio 2026:** `Cinechive.csproj` dosyasını açın, üstteki profil olarak **http** seçin ve **F5** (veya Ctrl+F5) basın.

**Komut satırı:** proje klasöründe:

```powershell
dotnet run --launch-profile http
```

Tarayıcıda `http://localhost:5104` adresini açın.

Uygulama açılırken `DataSeeder` çalışır: roller yoksa ekler, hiç admin yoksa `elif.sezgin / Elif123!` hesabını uygulamanın kendi `PasswordHasher`'ı ile oluşturur. Veri tabanı kurulmamışsa uygulama çökmez, konsola uyarı yazar.

---

## 6. Test hesapları

| Kullanıcı adı | E-posta | Şifre | Rol | Durum |
|---|---|---|---|---|
| `elif.sezgin` | elif.sezgin@cinechive.local | `Elif123!` | Admin | Aktif |
| `sng` | suheda.gezer@cinechive.local | `Suheda123!` | User | Aktif |
| `rcengel` | rabia.cengel@cinechive.local | `Rabia123!` | User | Aktif |
| `mcetin` | murat.cetin@cinechive.local | `Murat123!` | User | Aktif |
| `gorkemtsc` | gorkem.tasci@cinechive.local | `Gorkem123!` | User | **Pasif** (giriş yapamaz) |

Seed'deki şifre hash'leri uygulamanın kendi algoritmasıyla (PBKDF2-SHA256, 100.000 iterasyon) **gerçekten hesaplanmıştır**; giriş yapılarak doğrulanmıştır.

---

## 7. Proje yapısı

```
Cinechive/
├── Areas/Admin/                  Yönetim paneli (ayrı Area, ayrı layout)
│   ├── Controllers/              Dashboard, Users, Films, Directors, Genres, Reviews  [Authorize(Roles="Admin")]
│   └── Views/                    _AdminLayout (sol yan menü) + sayfa görünümleri
├── Controllers/                  Home, Account, Dashboard, Films, Diary, Watchlist, Likes, Profile, Lists, Members
├── Data/                         ADO.NET katmanı
│   ├── DbHelper.cs               Tek bağlantı yardımcısı (using ile aç/kapat, parametreli komutlar)
│   ├── SqlHelper.cs              LIKE kaçışı, SqlException -> Türkçe mesaj, IsDBNull kontrollü okuyucular
│   └── *Repository.cs            Her tablo grubu için elle yazılmış SQL
├── Database/                     00_full_setup.sql, 01_schema.sql, 02_seed.sql
├── Docs/                         Rapor metni, sayfa taslakları, video senaryosu, savunma notu, teslim rehberi
├── Models/                       Tablo karşılığı sınıflar (User, Film, DiaryLog, ...)
├── Services/                     PasswordHasher, DataSeeder, ClaimsPrincipalExtensions, UiFormat
├── ViewModels/                   Form/sayfa modelleri, PagedResult<T>
├── Views/                        _Layout (kullanıcı), paylaşılan partial'lar, sayfa görünümleri
├── wwwroot/                      site.css (kullanıcı teması), admin.css (admin teması), site.js
├── kod_birlestir.ps1             Tüm .cs/.cshtml dosyalarını tum_kodlar.txt'ye birleştirir
├── appsettings.json              Connection string
└── Program.cs                    DI, cookie auth, hata sayfaları, rotalar
```

**İstek akışı:** Tarayıcı → `Controller` → `Repository` (ADO.NET, parametreli SQL) → MSSQL → `Model/ViewModel` → `View` (Razor) → HTML.

---

## 8. Veri tabanı — ER diyagramı

```mermaid
erDiagram
    Roles ||--o{ Users : "sahip"
    Users ||--o{ DiaryLogs : "yazar"
    Users ||--o{ Watchlist : "ekler"
    Users ||--o{ FilmLikes : "beğenir"
    Users ||--o{ UserLists : "oluşturur"
    Directors ||--o{ Films : "yönetir"
    Films ||--o{ FilmGenres : ""
    Genres ||--o{ FilmGenres : ""
    Films ||--o{ DiaryLogs : "loglanır"
    Films ||--o{ Watchlist : ""
    Films ||--o{ FilmLikes : ""
    Films ||--o{ ListItems : ""
    UserLists ||--o{ ListItems : "içerir"

    Roles {
        int RoleId PK
        nvarchar RoleName UK
    }
    Users {
        int UserId PK
        nvarchar Username UK
        nvarchar Email UK
        varbinary PasswordHash
        varbinary PasswordSalt
        nvarchar FullName
        nvarchar Bio
        nvarchar AvatarUrl
        int RoleId FK
        bit IsActive
        datetime2 CreatedAt
        datetime2 LastLoginAt
    }
    Directors {
        int DirectorId PK
        nvarchar FullName UK
        smallint BirthYear
        nvarchar Country
    }
    Genres {
        int GenreId PK
        nvarchar GenreName UK
    }
    Films {
        int FilmId PK
        nvarchar Title
        nvarchar OriginalTitle
        smallint ReleaseYear
        smallint DurationMinutes
        nvarchar Synopsis
        nvarchar PosterUrl
        int DirectorId FK
        datetime2 CreatedAt
    }
    FilmGenres {
        int FilmId PK, FK
        int GenreId PK, FK
    }
    DiaryLogs {
        int LogId PK
        int UserId FK
        int FilmId FK
        date WatchedDate
        decimal Rating
        nvarchar ReviewText
        bit IsRewatch
        bit ContainsSpoiler
        datetime2 CreatedAt
        datetime2 UpdatedAt
    }
    Watchlist {
        int UserId PK, FK
        int FilmId PK, FK
        datetime2 AddedAt
    }
    FilmLikes {
        int UserId PK, FK
        int FilmId PK, FK
        datetime2 LikedAt
    }
    UserLists {
        int ListId PK
        int UserId FK
        nvarchar ListName
        nvarchar Description
        bit IsPublic
        datetime2 CreatedAt
    }
    ListItems {
        int ListId PK, FK
        int FilmId PK, FK
        int Position
        datetime2 AddedAt
    }
```

### Tabloların kısa açıklaması

| # | Tablo | Açıklama | Önemli kısıtlar |
|---|---|---|---|
| 1 | **Roles** | Sistem rolleri: Admin, User | `RoleName` UNIQUE |
| 2 | **Users** | Üyeler; şifre hash + salt olarak saklanır | `Username`, `Email` UNIQUE; `CHECK LEN(Username)>=3`; e-posta biçim CHECK; `RoleId` FK |
| 3 | **Directors** | Yönetmenler | `FullName` UNIQUE; `CHECK BirthYear 1850-2025` |
| 4 | **Genres** | Film türleri | `GenreName` UNIQUE |
| 5 | **Films** | Filmler | `UNIQUE(Title, ReleaseYear)`; `CHECK ReleaseYear 1888-2100`; `CHECK DurationMinutes 1-600`; `DirectorId` FK |
| 6 | **FilmGenres** | Film–tür çoka-çok ilişkisi | Bileşik PK `(FilmId, GenreId)` |
| 7 | **DiaryLogs** | İzleme günlüğü (log): tarih, puan, inceleme, tekrar izleme, spoiler | `CHECK Rating 0.5-5.0` ve yarım adım; `UNIQUE(UserId, FilmId, WatchedDate)` |
| 8 | **Watchlist** | İzlenecekler | Bileşik PK `(UserId, FilmId)` |
| 9 | **FilmLikes** | Beğeniler | Bileşik PK `(UserId, FilmId)` |
| 10 | **UserLists** | Kullanıcının özel listeleri (Öncelik 2) | `UNIQUE(UserId, ListName)` |
| 11 | **ListItems** | Liste içindeki filmler (Öncelik 2) | Bileşik PK `(ListId, FilmId)`; `CHECK Position >= 1` |

Çekirdek (Öncelik 1) işlevler ilk 9 tabloyu kullanır; `UserLists`/`ListItems` olmadan da asgari koşullar karşılanır.

### ON DELETE kararları

| İlişki | Davranış | Gerekçe |
|---|---|---|
| Films → FilmGenres, DiaryLogs, Watchlist, FilmLikes, ListItems | **CASCADE** | Film silinince ona bağlı kayıtların anlamı kalmaz. Admin silmeden önce onay ekranında kaç kaydın silineceğini görür. |
| Users → DiaryLogs, Watchlist, FilmLikes, UserLists | **CASCADE** | Admin bir kullanıcıyı silerse kişisel verileri de silinir (onay modalında sayılar gösterilir). |
| UserLists → ListItems | **CASCADE** | Liste silinince öğeleri de silinir. |
| Directors → Films | **NO ACTION (engelle)** | Filmi olan yönetmen silinemez. Uygulama önce sayıyı kontrol edip "X filmi var, silinemez" mesajı verir; DB'deki FK ayrıca güvence sağlar (547 hatası anlamlı mesaja çevrilir). |
| Genres → FilmGenres | **NO ACTION (engelle)** | Bir filmde kullanılan tür silinemez (aynı mantık). |
| Roles → Users | **NO ACTION** | Kullanıcısı olan rol silinemez. |

---

## 9. Mükerrer kayıt engelleme (hem DB hem uygulama)

| Durum | Veri tabanı | Uygulama (INSERT'ten önce) |
|---|---|---|
| Aynı kullanıcı adı / e-posta | `UQ_Users_Username`, `UQ_Users_Email` | `UsernameExistsAsync`, `EmailExistsAsync` + alan altında mesaj |
| Aynı film (başlık + yıl) | `UQ_Films_Title_Year` | `FilmRepository.ExistsAsync` |
| Aynı yönetmen / tür | `UQ_Directors_FullName`, `UQ_Genres_GenreName` | `ExistsAsync` |
| Aynı film watchlist'e / beğeniye iki kez | Bileşik PK | `ExistsAsync` sonra INSERT; ayrıca 2627 hatası yakalanır |
| Aynı film aynı listeye | Bileşik PK | Transaction içinde kontrol |
| Aynı kullanıcı + film + izleme tarihi | `UQ_DiaryLogs_User_Film_Date` | `ExistsSameDateAsync` (rewatch farklı tarihle serbest) |

---

## 10. Güvenlik özeti

- **SQL Injection:** Tüm sorgular `SqlParameter` ile ve tip belirtilerek çalışır. Dinamik `ORDER BY` sütunu yalnızca beyaz listedeki sabit ifadelerden seçilir. LIKE araması için `%`, `_`, `[` karakterleri C#'ta kaçırılır ve değer parametre olarak gönderilir.
- **Şifreler:** Açık metin saklanmaz; PBKDF2 + kullanıcıya özel salt; sabit zamanlı karşılaştırma.
- **Oturum:** HttpOnly, SameSite=Lax, SecurePolicy=SameAsRequest, 2 saat + SlidingExpiration. Her istekte `OnValidatePrincipal` ile kullanıcının hâlâ aktif olduğu ve rolünün değişmediği kontrol edilir.
- **Yetki:** Controller seviyesinde `[Authorize]` / `[Authorize(Roles="Admin")]`. Giriş yoksa Login'e, rol yetmiyorsa AccessDenied'a yönlendirilir.
- **IDOR:** Kullanıcı kayıtlarını değiştiren her sorguda `WHERE LogId=@id AND UserId=@currentUserId` (listeler için `ListId ... AND UserId`).
- **CSRF:** Global `AutoValidateAntiforgeryToken`; silme ve durum değiştirme işlemleri yalnızca POST.
- **XSS:** Razor otomatik HTML-encode eder; `Html.Raw` kullanılmadı. Modal metni JS'de `textContent` ile yazılır.
- **Open redirect:** `returnUrl` yalnızca `Url.IsLocalUrl` ise kullanılır.
- **Hatalar:** `UseExceptionHandler` + özel 403/404/500 sayfaları; `SqlException` 2627/2601/547 kodları Türkçe mesaja çevrilir, teknik ayrıntı gösterilmez.
- **Admin kuralları:** Admin kendi hesabını silemez, pasifleştiremez, rolünü düşüremez; son aktif admin silinemez/pasifleştirilemez/rolü düşürülemez.
- **Afiş yükleme:** Uzantı beyaz listesi (.jpg/.jpeg/.png/.webp), 2 MB sınırı (uygulama + Kestrel/FormOptions), imza (magic bytes) kontrolü, rastgele GUID dosya adı, `wwwroot/posters` dışına çıkamayan silme, yalnızca https bağlantı. Sunucu dış afiş adreslerine istek atmaz (SSRF yok).

---

## 11. Varsayımlar

1. Ödevdeki "ASP.NET MVC" ifadesi ASP.NET Core MVC olarak yorumlandı.
2. Filmler ziyaretçilere de açık (keşfet + detay); loglama, beğeni, watchlist ve listeler giriş gerektirir.
3. Puan her logda zorunludur (0,5–5,0, yarım adımlarla). Formda kültür (virgül/nokta) sorunlarını önlemek için puan "yarım yıldız sayısı" (1–10) olarak taşınır ve sunucuda 2'ye bölünür.
4. Log düzenlenirken film değiştirilemez (yalnızca tarih, puan, inceleme, rewatch, spoiler).
5. Admin moderasyonunda iki seçenek vardır: inceleme **metnini kaldırmak** (log ve puan kalır) veya logu tamamen silmek.
6. Seed verisinde afiş bağlantısı uydurulmadı; `02_seed.sql` sonrası `PosterUrl` boştur. Afişler isteğe bağlıdır: admin panelinden TMDB'den toplu olarak getirilebilir, dosya yüklenebilir veya https bağlantısı girilebilir. Afiş yoksa ya da yüklenemezse film adından renk üreten CSS afiş kutusu gösterilir (bkz. bölüm 13).
7. Seed filmlerinin Türkçe adları yaygın Türkiye gösterim adlarıdır; süreler yaygın kabul gören sinema sürüm süreleridir. Özetler kısa, özgün Türkçe metinlerdir.
8. "Bugün / bu ay eklenen log" istatistiği logun sisteme eklenme zamanına (`CreatedAt`), aylık grafik ise izleme tarihine (`WatchedDate`) göredir.
9. Admin sayfaları `/Admin/...` adresindedir; admin girişte doğrudan Yönetim Paneli'ne yönlendirilir, isterse "Siteye dön" ile kullanıcı arayüzünü de gezebilir.
10. Bootstrap Icons CDN'den yüklenir (Bootstrap, jQuery ve doğrulama betikleri projede yereldir).

---

## 12. Teslim belgeleri

`Docs/` klasöründe:

- `WORD_RAPORU.md` — Word raporuna kopyalanacak metin (3 başlık + Yapay Zeka Kullanımı)
- `SAYFA_TASLAKLARI.md` — ASCII wireframe'ler ve sayfa işlemleri
- `EKRAN_KAYDI_SENARYOSU.md` — video kuralları ve numaralı çekim adımları
- `SAVUNMA_NOTU.md` — sözlü sınav hazırlığı
- `TESLIM_REHBERI.md` — teslim klasörü, .bak yedeği ve sıkıştırma adımları
- `AFIS_DESTEGI.md` — afiş özelliğinin ilk sürümünün değişiklik listesi (BUL/DEĞİŞTİR), güvenlik kontrol listesi ve test adımları
- `TMDB_OTOMATIK_AFIS.md` — TMDB'den otomatik afiş getirme değişiklikleri (BUL/DEĞİŞTİR) ve test adımları

---

## 13. Film afişleri

- **Klasör:** `wwwroot/posters` projede hazırdır (içinde yalnızca `.gitkeep` vardır). `wwwroot` altındaki her dosya projeye otomatik dahildir. Afiş dosyaları uygulama tarafından GUID adıyla buraya yazılır; elle dosya kopyalamak veya SQL çalıştırmak gerekmez.
- **Otomatik (TMDB):** Yönetim Paneli > Filmler sayfasının üstündeki **TMDB afişleri** kutusu:
  - **TMDB bağlantısını test et:** tek hafif istekle anahtarı dener; sonuç gerçek sebebiyle gösterilir (anahtar tanımlı değil / biçim tanınmadı / 401 anahtar reddedildi / ağ hatası / zaman aşımı / beklenmeyen HTTP durumu).
  - **Eksik afişleri TMDB'den getir:** afişi boş olan veya `/posters/...` yolu olup dosyası diskte bulunmayan filmleri işler. Dış `https://` afişlere dokunmaz.
  - **Tümünü yeniden getir** (onay penceresiyle): dosyası duran yerel afişleri de yeniler, eski yerel dosyaları siler.
  - Bitince özet sayfası: işlenen, indirilen, bulunamayan filmler ve nedenleri. Bulunamayan filmin afişi boş kalır, CSS kutusu görünür.
  - Eşleştirme sıkıdır: yalnızca yılı birebir aynı ve başlığı (Türkçe ad veya orijinal ad) eşleşen sonuç kabul edilir; birden fazla aday varsa en çok oy alan seçilir.
- **Elle (admin formu):** Film ekle/düzenle formunda dosya yükleme (en fazla 2 MB) veya https bağlantısı; düzenlemede "Mevcut afişi kaldır". Anahtar tanımlıysa "Afişi TMDB'den bul" ile tek film için seçim yapılabilir.

### TMDB anahtarı

1. https://www.themoviedb.org adresinde ücretsiz hesap açın → **Settings > API**.
2. Sayfadaki iki değerden **birini** kullanın; uygulama biçiminden otomatik anlar:
   - **API Key** (32 karakter, ör. `a1b2...`) → istekte `?api_key=` parametresi olarak gönderilir.
   - **API Read Access Token** (`eyJ` ile başlayan uzun metin) → `Authorization: Bearer` başlığı olarak gönderilir.
3. Anahtarı koda veya `appsettings.json`'a yazmayın; proje klasöründe User Secrets ile kaydedin:
   ```powershell
   dotnet user-secrets set "Tmdb:ApiKey" "ANAHTARINIZ"
   ```
   (Visual Studio'da: projeye sağ tık > **Manage User Secrets** > `{ "Tmdb": { "ApiKey": "ANAHTARINIZ" } }`.) User Secrets yalnızca Development ortamında okunur; `appsettings.json`'daki `Tmdb:ApiKey` alanı bilerek boştur.
4. Uygulamayı yeniden başlatın ve **TMDB bağlantısını test et** düğmesine basın. Anahtar tanımlıyken alt bilgide TMDB atıf metni görünür: *This product uses the TMDB API but is not endorsed or certified by TMDB.*

Güvenlik: Sunucu yalnızca `api.themoviedb.org` (arama/test) ve `image.tmdb.org` (afiş indirme) adreslerine istek atar. Kimlik bilgisi yalnızca API isteklerine eklenir, resim isteklerine eklenmez. Anahtar ekranda gösterilmez ve loglanmaz; TMDB HttpClient'ının istek logları kapalıdır. İndirilen afiş en fazla 2 MB okunur, imzası kontrol edilir ve GUID adıyla kaydedilir. İstekler arasında 300 ms beklenir, her isteğin zaman aşımı 10 sn'dir.