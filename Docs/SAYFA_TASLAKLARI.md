# Cinechive — Sayfa Taslakları (Wireframe)

Bu taslaklar Word raporunun 1. başlığında ("Sistemin içeriği, tanıtımı ve işleyişi") kullanılmak içindir. Her taslağın altında o sayfada yapılabilecek işlemler listelenmiştir. Kullanıcı paneli koyu lacivert zemin + yeşil aksanlıdır; yönetim paneli sol yan menülü ve mor/amber aksanlıdır.

---

## 1. Giriş sayfası — `/Account/Login`

```
+--------------------------------------------------------------------------------+
| [logo] cinechive   KEŞFET                                     Giriş  [Kayıt Ol]|
+--------------------------------------------------------------------------------+
|                                                                                |
|                   +-------------------------------------------+                |
|                   |  -> Giriş yap                             |                |
|                   |  [!] Kullanıcı adı/e-posta veya şifre ... |  (hata varsa)  |
|                   |  Kullanıcı Adı veya E-posta               |                |
|                   |  [_______________________________]        |                |
|                   |  Şifre                                    |                |
|                   |  [_______________________________]        |                |
|                   |  [x] Beni hatırla                         |                |
|                   |  [          GİRİŞ YAP          ]          |                |
|                   |  Hesabın yok mu? Kayıt ol                 |                |
|                   +-------------------------------------------+                |
+--------------------------------------------------------------------------------+
| (c) Cinechive                                   ASP.NET Core MVC · ADO.NET     |
+--------------------------------------------------------------------------------+
```

**İşlemler:**
- Kullanıcı adı **veya** e-posta + şifre ile giriş.
- Boş alanlar istemci (jQuery Validation) ve sunucu tarafında doğrulanır; hata alan altında gösterilir.
- Hesap yok / şifre yanlış / hesap pasif durumlarında hesabın varlığını belli etmeyen tek bir genel mesaj.
- "Beni hatırla" ile kalıcı cookie.
- Başarılı girişte Admin → Yönetim Paneli, User → Kullanıcı Paneli; korumalı bir sayfadan gelindiyse (`returnUrl`) oraya dönülür.

---

## 2. Kayıt sayfası — `/Account/Register`

```
+--------------------------------------------------------------------------------+
| [logo] cinechive   KEŞFET                                     Giriş  [Kayıt Ol]|
+--------------------------------------------------------------------------------+
|            +--------------------------------------------------------+          |
|            |  + Cinechive'a katıl                                   |          |
|            |  Kullanıcı Adı              Ad Soyad                   |          |
|            |  [______________]           [______________]           |          |
|            |  ! Bu kullanıcı adı zaten kullanılıyor.  (hata örneği)  |          |
|            |  E-posta                                               |          |
|            |  [____________________________________________]       |          |
|            |  Şifre                      Şifre (Tekrar)             |          |
|            |  [______________]           [______________]           |          |
|            |  Şifre en az 8 karakter; büyük/küçük harf ve rakam.    |          |
|            |  [                 KAYIT OL                  ]         |          |
|            |  Zaten hesabın var mı? Giriş yap                       |          |
|            +--------------------------------------------------------+          |
+--------------------------------------------------------------------------------+
```

**İşlemler:**
- Zorunlu alan, e-posta formatı, kullanıcı adı formatı (harf/rakam/_/.), şifre gücü ve şifre eşleşmesi doğrulaması.
- Kullanıcı adı **veya** e-posta zaten kayıtlıysa ilgili alanın altında açıklayıcı hata.
- Şifre PBKDF2 ile hash'lenip kaydedilir; yeni hesap `User` rolü ve aktif olarak açılır.
- Başarıda yeşil bildirimle Giriş sayfasına yönlendirme.

---

## 3. Kullanıcı Dashboard'u — `/Dashboard`

```
+--------------------------------------------------------------------------------+
| [logo] KEŞFET PANELİM GÜNLÜĞÜM İZLENECEKLER BEĞENİLER LİSTELERİM [+Log] [user▼]|
+--------------------------------------------------------------------------------+
| [✓ Hoş geldin, Şüheda Nur Gezer!]                                         (alert)  |
|  (ŞG)  Hoş geldin, Şüheda Nur Gezer!                       [+ Log Ekle] [Profil]   |
|        @sng · e-posta · Üyelik: 15 Eyl 2025 · Son giriş: ...            |
| +----------+ +----------+ +----------+ +----------+ +----------+ +----------+  |
| | 10       | | 7        | | 4,4      | | 27,8     | | 4        | | 5        |  |
| | İzlenen  | | Bu yıl   | | Ort. puan| | Toplam   | | İzlenecek| | Beğeni   |  |
| | film     | |          | |          | | saat     | |          | |          |  |
| +----------+ +----------+ +----------+ +----------+ +----------+ +----------+  |
| +-------------------------------------+  +----------------------------------+  |
| | Son loglarım                 Tümü » |  | En yüksek puan verdiğim filmler  |  |
| | [afiş] Başlangıç (2010) ↻  ★★★★½    |  | 1. 2001: Uzay Macerası      5,0  |  |
| | [afiş] Oppenheimer (2023)  ★★★★     |  | 2. Yıldızlararası           5,0  |  |
| | [afiş] Yaratık (1979)      ★★★½     |  +----------------------------------+  |
| | ...                                 |  | Tür dağılımı                     |  |
| +-------------------------------------+  | Bilim Kurgu  ██████████████ 8    |  |
|                                          | Dram         ████████       5    |  |
|                                          +----------------------------------+  |
+--------------------------------------------------------------------------------+
```

**İşlemler:**
- Kullanıcı bilgilerini görme (ad, kullanıcı adı, e-posta, üyelik ve son giriş tarihi, biyografi).
- Kişisel istatistikler: toplam izlenen film/log, bu yıl izlenen, ortalama puan, toplam izleme süresi (saat), watchlist ve beğeni sayısı.
- Son 5 log, en yüksek puan verilen 5 film, tür dağılımı (CSS çubuk grafik).
- Log ekleme, profil, watchlist ve beğenilere hızlı geçiş.

---

## 4. Film listesi (Keşfet) — `/Films`

```
+--------------------------------------------------------------------------------+
| [logo] KEŞFET PANELİM GÜNLÜĞÜM ...                              [+Log] [user▼] |
+--------------------------------------------------------------------------------+
|  🎞 Filmleri Keşfet                                                            |
| +----------------------------------------------------------------------------+ |
| | Ara               Tür          Yıl≥   Yıl≤   Sırala                         | |
| | [film/yönetmen ] [Tümü    ▼] [1950] [1960] [Popülerlik ▼] [Uygula] [x]    | |
| +----------------------------------------------------------------------------+ |
|  +------+ +------+ +------+ +------+ +------+ +------+                         |
|  |afiş  | |afiş  | |afiş  | |afiş  | |afiş  | |afiş  |   (6 sütunlu ızgara)     |
|  |      | |      | |      | |      | |      | |      |                         |
|  +------+ +------+ +------+ +------+ +------+ +------+                         |
|  Başlangıç Ruhların  2001...  ...                                              |
|  2010·Nolan  ...                                                               |
|  ★★★★½ 4,5 👁2                                                                  |
|  [Aksiyon][Bilim Kurgu]                                                        |
|  ...                                                                           |
|  Toplam 42 kayıt · Sayfa 1 / 4                         [«][1][2][3][4][»]      |
+--------------------------------------------------------------------------------+
```

**İşlemler:**
- Başlık / orijinal ad / yönetmen adına göre arama (SQL `WHERE ... LIKE @q`).
- Tür ve yıl aralığı filtresi.
- Sıralama: popülerlik (log sayısı), ortalama puan, başlık A-Z / Z-A, yıl (beyaz listeli `ORDER BY`).
- Sayfalama (`OFFSET/FETCH`, sayfa başı 12 film); filtreler sayfalar arasında korunur.
- Karta tıklayınca film detayına geçiş. Sonuç yoksa "Kayıt bulunamadı".

---

## 5. Film detay — `/Films/Details/{id}`

```
+--------------------------------------------------------------------------------+
| [logo] KEŞFET PANELİM ...                                       [+Log] [user▼] |
+--------------------------------------------------------------------------------+
| +-----------+   Başlangıç 2010                                                 |
| |           |   Inception                                                      |
| |   AFİŞ    |   Yönetmen: Christopher Nolan · 🕑 2 sa 28 dk                     |
| |  (CSS)    |   [Aksiyon] [Bilim Kurgu] [Gerilim]                              |
| |           |   Rüyalara sızarak fikir çalan bir ekip...                       |
| +-----------+   +--------------+ +-------------------------------------+      |
| [ Logla      ]  | Site ort.    | | Puan dağılımı  👁2 log ♥1 🕑0        |      |
| [ İzlenecek+ ]  |   4,5 ★★★★½  | |  ▁ ▁ ▁ ▁ ▁ ▁ ▁ ▁ █ ▁  (½ ... 5★)     |      |
| [ ♥ Beğen    ]  +--------------+ +-------------------------------------+      |
| [Liste ▼][+]    İNCELEMELER (2)                                                |
|                 (S) sng ★★★★½ 05 Ara 2026 [tekrar]                      |
|                     ▸ Bu inceleme spoiler içeriyor — görmek için tıkla         |
|                 (S) sng ★★★★½ 04 Eki 2025                               |
|                     Katmanlı kurgusu hâlâ etkileyici...                        |
|                 Toplam 2 kayıt · Sayfa 1 / 1                                   |
+--------------------------------------------------------------------------------+
```

**İşlemler:**
- Film bilgileri, türler, özet, site ortalaması (AVG), log/beğeni/watchlist sayısı, puan dağılımı (GROUP BY).
- **Logla** (ilk kez / tekrar), **İzleneceklere ekle/çıkar**, **Beğen/Vazgeç**, **Listeye ekle** (giriş gerekli).
- İncelemeler sayfalı; spoiler içerenler tıklanınca açılan kutuda gizli.
- Giriş yapılmamışsa butonların yerine "giriş yap" bağlantısı.

---

## 6. Log formu (ekle / düzenle) — `/Diary/Create`, `/Diary/Edit/{id}`

```
+--------------------------------------------------------------------------------+
| [logo] KEŞFET PANELİM GÜNLÜĞÜM ...                              [+Log] [user▼] |
+--------------------------------------------------------------------------------+
|          +--------------------------------------------------------------+      |
|          | 📓 Günlüğe film ekle                                         |      |
|          | Film                                                         |      |
|          | [ Ucuz Roman (1994)                            ]  (veya ▼)   |      |
|          | İzleme Tarihi             Puan                               |      |
|          | [19.12.2026  📅]          ★ ★ ★ ⯪ ☆   3,5 / 5 yıldız          |      |
|          | ! İzleme tarihi gelecekte olamaz.   (hata örneği)            |      |
|          | İnceleme                                                     |      |
|          | [                                                    ]       |      |
|          | [                                                    ]       |      |
|          | En fazla 2000 karakter.                                      |      |
|          | (o) Tekrar izleme      (o) Spoiler içeriyor                  |      |
|          | [💾 Kaydet] [Vazgeç]                          [🗑 Sil] (edit) |      |
|          +--------------------------------------------------------------+      |
+--------------------------------------------------------------------------------+
```

**İşlemler:**
- Film seçimi (detaydan gelindiyse sabit), izleme tarihi (gelecek tarih yasak), yarım yıldız puan seçici (fare / klavye ← →), inceleme (max 2000), tekrar izleme ve spoiler anahtarları.
- Aynı film + aynı tarih için ikinci log engellenir (farklı tarihle tekrar izleme serbest).
- Düzenlemede yalnızca kayıt sahibi erişebilir; başkasının logu 404 döner. Sil butonu onay modalı açar (POST).

---

## 7. Admin Dashboard — `/Admin/Dashboard`

```
+-------------------+------------------------------------------------------------+
| [logo] cinechive  | 🛡 Yönetim Paneli / Dashboard          elif.sezgin [Admin] [Çıkış]|
| 🛡 YÖNETİM PANELİ  +------------------------------------------------------------+
| GENEL             | +---------+ +---------+ +---------+ +---------+            |
| ▣ Dashboard       | | 5       | | 4       | | 42      | | 31      |            |
| KULLANICILAR      | | Toplam  | | Aktif   | | Film    | | Toplam  |            |
| 👥 Kullanıcı Yön. | | kullanıcı| | 1 pasif | | 15 yön. | | log     |            |
| İÇERİK            | +---------+ +---------+ +---------+ +---------+            |
| 🎞 Filmler         | | Bugün   | | Bu ay   | | Pasif   | | Site ort|            |
| 🎬 Yönetmenler     | +---------+ +---------+ +---------+ +---------+            |
| 🏷 Türler          | +----------------+ +----------------+ +----------------+   |
| 💬 Moderasyon      | | En çok loglanan| | En yüksek puan | | Son kayıt olan |   |
| SİTE              | | 1 Başlangıç  2 | | 1 2001...  5,0 | | gorkemtsc pasif|  |
| ↗ Siteye dön      | | 2 Ruhların.. 2 | | 2 Baba     5,0 | | mcetin ...  |  |
|                   | +----------------+ +----------------+ +----------------+   |
|                   | +-----------------------------+ +-------------------------+|
|                   | | Son 6 ayda izlenen film     | | Hızlı işlemler          ||
|                   | | Tem 2026 ███          3     | | [+Film][+Yönetmen][+Tür]||
|                   | | Ağu 2026 ██████       5     | | [Pasif kullanıcılar]    ||
|                   | +-----------------------------+ +-------------------------+|
+-------------------+------------------------------------------------------------+
```

**İşlemler:**
- 8 istatistik kutusu: toplam kullanıcı, aktif/pasif, film/yönetmen/tür, toplam log, bugün ve bu ay eklenen log, pasif kullanıcı, site ortalama puanı (gerçek `COUNT`/`AVG` sorguları).
- En çok loglanan 5 film, en yüksek ortalama puanlı 5 film (`GROUP BY` + `JOIN`), son kayıt olan 5 kullanıcı, son 6 ayın log grafiği.
- Hızlı işlem butonları. Normal kullanıcı bu sayfaya girerse "Erişim engellendi" sayfasına yönlendirilir.

---

## 8. Admin film listesi — `/Admin/Films`

```
+-------------------+------------------------------------------------------------+
| (sol menü)        | 🛡 Yönetim Paneli / Filmler                                 |
|                   +------------------------------------------------------------+
|                   | Toplam 42 film                              [+ Yeni film]  |
|                   | +--------------------------------------------------------+ |
|                   | | Ara [____] Yönetmen[▼] Tür[▼] Yıl≥[__] Yıl≤[__] Sırala[▼]| |
|                   | | [Filtrele] [x]                                          | |
|                   | +--------------------------------------------------------+ |
|                   | | #  | Film        | Yıl | Yönetmen | Türler | Log | Ort | ⚙ | |
|                   | |----+-------------+-----+----------+--------+-----+-----+---| |
|                   | | 42 | Bıçak Sırtı | 1982| R. Scott | BK,Ger.|  0  |  -  |👁✎🗑| |
|                   | | 41 | Gladyatör   | 2000| R. Scott | ...    |  0  |  -  |👁✎🗑| |
|                   | | .. |             |     |          |        |     |     |   | |
|                   | +--------------------------------------------------------+ |
|                   | Toplam 42 kayıt · Sayfa 1 / 5          [«][1][2][3]..[»]  |
+-------------------+------------------------------------------------------------+

Silme onay ekranı (/Admin/Films/Delete/{id}):
   +------------------------------------------------------------+
   | ⛔ Silme onayı                                              |
   | Başlangıç (2010) — Christopher Nolan                       |
   | ⚠ Bu filmin 2 logu, 0 watchlist kaydı, 1 beğenisi ve       |
   |   1 liste öğesi de silinecek (ON DELETE CASCADE).          |
   | [🗑 Evet, filmi sil] -> Bootstrap modal: "Son kez onay?"     |
   | [Vazgeç]                                                   |
   +------------------------------------------------------------+
```

**İşlemler:**
- Listeleme (sayfalı), arama (başlık/yönetmen), yönetmen/tür/yıl filtresi, 7 farklı sıralama.
- Görüntüle (ilişkili veriler: log, ortalama puan, watchlist, beğeni, liste sayıları + son loglar), Yeni film, Düzenle.
- Ekle/Düzenle formunda yönetmen seçimi ve **çoklu tür** (checkbox) — `SqlTransaction` ile tek işlemde kaydedilir.
- Mükerrer başlık+yıl engeli.
- Silme: önce onay ekranı (ilişkili kayıt sayıları), sonra Bootstrap modal, POST + antiforgery.
