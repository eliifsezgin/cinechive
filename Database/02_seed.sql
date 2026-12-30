/* =====================================================================
   Cinechive - 02_seed.sql
   Örnek verileri yükler. Yalnızca kullanıcısı olmayan veri tabanında çalışır: tabloları temizler,
   kimlik (IDENTITY) sayaçlarını sıfırlar, sonra yeniden ekler.
   Kullanıcı şifre hash'leri uygulamanın kendi PasswordHasher sınıfıyla
   (PBKDF2-SHA256, 100.000 iterasyon, 16 bayt salt) hesaplanmıştır:
       elif.sezgin / Elif123!     (Admin)
       sng         / Suheda123!
       rcengel     / Rabia123!
       mcetin      / Murat123!
       gorkemtsc   / Gorkem123!   (pasif)
   ===================================================================== */
USE Cinechive;
GO

/* Koruma: içinde kullanıcı olan bir veri tabanında bu dosya HİÇBİR ŞEY yapmaz (mevcut veriler silinmesin).
   Baştan kurmak için önce Cinechive veri tabanını kendiniz silin. */
IF OBJECT_ID(N'dbo.Users', N'U') IS NOT NULL
   AND EXISTS (SELECT 1 FROM sys.partitions WHERE object_id = OBJECT_ID(N'dbo.Users', N'U') AND index_id IN (0, 1) AND rows > 0)
BEGIN
    RAISERROR(N'Veri tabanı dolu. Mevcut veriler korunsun diye kurulum durduruldu.', 16, 1);
    SET NOEXEC ON;
END
GO

SET NOCOUNT ON;

/* ---------- Mevcut veriyi temizle (bağımlılık sırasına göre) ---------- */
DELETE FROM dbo.ListItems;
DELETE FROM dbo.UserLists;
DELETE FROM dbo.FilmLikes;
DELETE FROM dbo.Watchlist;
DELETE FROM dbo.DiaryLogs;
DELETE FROM dbo.FilmGenres;
DELETE FROM dbo.Films;
DELETE FROM dbo.Genres;
DELETE FROM dbo.Directors;
DELETE FROM dbo.Users;
DELETE FROM dbo.Roles;

/* Kimlik sayaçlarını sıfırla: yalnızca daha önce kullanılmış tablolarda (yeni tabloda RESEED 0 ilk değeri 0 yapardı) */

IF EXISTS (SELECT 1 FROM sys.identity_columns WHERE object_id = OBJECT_ID(N'dbo.Roles') AND last_value IS NOT NULL) DBCC CHECKIDENT ('dbo.Roles', RESEED, 0) WITH NO_INFOMSGS;
IF EXISTS (SELECT 1 FROM sys.identity_columns WHERE object_id = OBJECT_ID(N'dbo.Users') AND last_value IS NOT NULL) DBCC CHECKIDENT ('dbo.Users', RESEED, 0) WITH NO_INFOMSGS;
IF EXISTS (SELECT 1 FROM sys.identity_columns WHERE object_id = OBJECT_ID(N'dbo.Directors') AND last_value IS NOT NULL) DBCC CHECKIDENT ('dbo.Directors', RESEED, 0) WITH NO_INFOMSGS;
IF EXISTS (SELECT 1 FROM sys.identity_columns WHERE object_id = OBJECT_ID(N'dbo.Genres') AND last_value IS NOT NULL) DBCC CHECKIDENT ('dbo.Genres', RESEED, 0) WITH NO_INFOMSGS;
IF EXISTS (SELECT 1 FROM sys.identity_columns WHERE object_id = OBJECT_ID(N'dbo.Films') AND last_value IS NOT NULL) DBCC CHECKIDENT ('dbo.Films', RESEED, 0) WITH NO_INFOMSGS;
IF EXISTS (SELECT 1 FROM sys.identity_columns WHERE object_id = OBJECT_ID(N'dbo.DiaryLogs') AND last_value IS NOT NULL) DBCC CHECKIDENT ('dbo.DiaryLogs', RESEED, 0) WITH NO_INFOMSGS;
IF EXISTS (SELECT 1 FROM sys.identity_columns WHERE object_id = OBJECT_ID(N'dbo.UserLists') AND last_value IS NOT NULL) DBCC CHECKIDENT ('dbo.UserLists', RESEED, 0) WITH NO_INFOMSGS;
GO

/* ---------- Roller ---------- */
INSERT INTO dbo.Roles (RoleName) VALUES (N'Admin'), (N'User');
GO

/* ---------- Kullanıcılar (1 admin, 4 normal, gorkemtsc pasif) ---------- */
INSERT INTO dbo.Users (Username, Email, PasswordHash, PasswordSalt, FullName, Bio, AvatarUrl, RoleId, IsActive, CreatedAt, LastLoginAt)
VALUES
(N'elif.sezgin', N'elif.sezgin@cinechive.local', 0x6E9B5B239AA39CFAA2050E7523B80E4DC19AC7972DF1CAB23A730DACD7DA567D, 0x34E093CF9343E0675C730D91D9F5A956,
 N'Elif Sezgin', N'Cinechive yönetim hesabı.', NULL,
 (SELECT RoleId FROM dbo.Roles WHERE RoleName = N'Admin'), 1, '2025-09-01T10:00:00', NULL),
(N'sng', N'suheda.gezer@cinechive.local', 0x1154B301B4BD56CFCF65C886DD79F5233A0D3684CC4383168915B0139FD4FEF3, 0xA2263AE911514B1DF4E370A2F8277575,
 N'Şüheda Nur Gezer', N'Bilim kurgu ve yavaş sinema sever.', NULL,
 (SELECT RoleId FROM dbo.Roles WHERE RoleName = N'User'), 1, '2025-09-15T12:30:00', NULL),
(N'rcengel', N'rabia.cengel@cinechive.local', 0xD58D2F627111A6B4016DF94A34349F84F7616623A5083DF94AD4CE5C0F2769F9, 0x3BB601FCA97B8A152A6C6156D288AEFF,
 N'Rabia Çengel', N'Suç filmleri ve klasikler.', NULL,
 (SELECT RoleId FROM dbo.Roles WHERE RoleName = N'User'), 1, '2025-10-02T18:45:00', NULL),
(N'mcetin', N'murat.cetin@cinechive.local', 0x5FEB63314F36AFD2A35E61EE6DC7E694D71CB544E098FE95386DDDBAE7EE6570, 0xC9FD5FE738E0E30787697D2BB8660948,
 N'Murat Çetin', N'Animasyon ve Türk sineması takipçisi.', NULL,
 (SELECT RoleId FROM dbo.Roles WHERE RoleName = N'User'), 1, '2026-01-20T09:10:00', NULL),
(N'gorkemtsc', N'gorkem.tasci@cinechive.local', 0xEDCBD7FE9CC27127BD827E4A8D5CB105130EAADE3EF6447EFF57B032726B7574, 0x9D6FBFE03BCC8FC6A7099700DF61A97C,
 N'Görkem Taşcı', N'Bu hesap pasif durumdadır.', NULL,
 (SELECT RoleId FROM dbo.Roles WHERE RoleName = N'User'), 0, '2026-03-05T14:00:00', NULL);
GO

/* ---------- Yönetmenler (Wong Kar-wai'ye bilerek film bağlanmadı: silme senaryosu için) ---------- */
INSERT INTO dbo.Directors (FullName, BirthYear, Country) VALUES
(N'Christopher Nolan',   1970, N'Birleşik Krallık'),
(N'Stanley Kubrick',     1928, N'ABD'),
(N'Quentin Tarantino',   1963, N'ABD'),
(N'Nuri Bilge Ceylan',   1959, N'Türkiye'),
(N'Hayao Miyazaki',      1941, N'Japonya'),
(N'Martin Scorsese',     1942, N'ABD'),
(N'Francis Ford Coppola',1939, N'ABD'),
(N'Bong Joon-ho',        1969, N'Güney Kore'),
(N'Denis Villeneuve',    1967, N'Kanada'),
(N'David Fincher',       1962, N'ABD'),
(N'Steven Spielberg',    1946, N'ABD'),
(N'Akira Kurosawa',      1910, N'Japonya'),
(N'Alfred Hitchcock',    1899, N'Birleşik Krallık'),
(N'Ridley Scott',        1937, N'Birleşik Krallık'),
(N'Wong Kar-wai',        1958, N'Hong Kong');
GO

/* ---------- Türler (Müzikal bilerek boş: silme senaryosu için) ---------- */
INSERT INTO dbo.Genres (GenreName) VALUES
(N'Dram'), (N'Bilim Kurgu'), (N'Gerilim'), (N'Suç'), (N'Aksiyon'), (N'Macera'),
(N'Animasyon'), (N'Fantastik'), (N'Korku'), (N'Komedi'), (N'Savaş'), (N'Gizem'),
(N'Tarih'), (N'Biyografi'), (N'Western'), (N'Müzikal');
GO

/* ---------- Filmler (yönetmen adına göre bağlanır; PosterUrl bilerek boş) ---------- */
DECLARE @f TABLE (Title NVARCHAR(200), OriginalTitle NVARCHAR(200), ReleaseYear SMALLINT, DurationMinutes SMALLINT, Director NVARCHAR(100), Synopsis NVARCHAR(1000));
INSERT INTO @f VALUES
(N'Başlangıç', N'Inception', 2010, 148, N'Christopher Nolan', N'Rüyalara sızarak fikir çalan bir ekip, bu kez bir zihne fikir yerleştirmek zorundadır.'),
(N'Kara Şövalye', N'The Dark Knight', 2008, 152, N'Christopher Nolan', N'Batman, Gotham''ı kaosa sürükleyen Joker''e karşı ahlaki sınırlarını sorgular.'),
(N'Yıldızlararası', N'Interstellar', 2014, 169, N'Christopher Nolan', N'Dünya yaşanmaz hale gelirken bir grup astronot insanlık için yeni bir yuva aramaya çıkar.'),
(N'Akıl Defteri', N'Memento', 2000, 113, N'Christopher Nolan', N'Kısa süreli hafızasını yitirmiş bir adam, notlar ve dövmelerle karısının katilini arar.'),
(N'Oppenheimer', N'Oppenheimer', 2023, 180, N'Christopher Nolan', N'Atom bombasının geliştirilmesine öncülük eden fizikçinin hayatı ve vicdan muhasebesi.'),
(N'2001: Uzay Macerası', N'2001: A Space Odyssey', 1968, 149, N'Stanley Kubrick', N'Gizemli bir monolitin izini süren yolculuk, insanlığın evrimini ve yapay zekâyı sorgular.'),
(N'Cinnet', N'The Shining', 1980, 146, N'Stanley Kubrick', N'Kışın kapanan ıssız bir otelde bekçilik yapan yazarın akıl sağlığı giderek bozulur.'),
(N'Otomatik Portakal', N'A Clockwork Orange', 1971, 136, N'Stanley Kubrick', N'Şiddete düşkün bir genç, devletin deneysel ıslah yöntemine kobay olur.'),
(N'Ucuz Roman', N'Pulp Fiction', 1994, 154, N'Quentin Tarantino', N'Los Angeles yeraltı dünyasında birbirine bağlanan kiralık katil, boksör ve gangster hikâyeleri.'),
(N'Kill Bill: Vol. 1', N'Kill Bill: Vol. 1', 2003, 111, N'Quentin Tarantino', N'Düğününde saldırıya uğrayan eski bir suikastçi, intikam listesindeki isimlerin peşine düşer.'),
(N'Zincirsiz', N'Django Unchained', 2012, 165, N'Quentin Tarantino', N'Özgürlüğüne kavuşan bir köle, karısını kurtarmak için bir ödül avcısıyla yola çıkar.'),
(N'Soysuzlar Çetesi', N'Inglourious Basterds', 2009, 153, N'Quentin Tarantino', N'İkinci Dünya Savaşı''nda Nazi liderlerine yönelik iki ayrı suikast planı kesişir.'),
(N'Kış Uykusu', N'Kış Uykusu', 2014, 196, N'Nuri Bilge Ceylan', N'Kapadokya''da otel işleten emekli bir oyuncu, kış boyunca çevresindekilerle hesaplaşır.'),
(N'Bir Zamanlar Anadolu''da', N'Bir Zamanlar Anadolu''da', 2011, 157, N'Nuri Bilge Ceylan', N'Bir gece boyunca bozkırda ceset arayan ekip, kendi hayatlarının muhasebesini yapar.'),
(N'Ahlat Ağacı', N'Ahlat Ağacı', 2018, 188, N'Nuri Bilge Ceylan', N'Üniversiteden memleketine dönen genç bir yazar adayı, kitabını bastırmaya ve babasıyla yüzleşmeye çalışır.'),
(N'Uzak', N'Uzak', 2002, 110, N'Nuri Bilge Ceylan', N'İstanbul''da yalnız yaşayan bir fotoğrafçı, iş aramaya gelen akrabasıyla aynı evi paylaşır.'),
(N'Ruhların Kaçışı', N'Sen to Chihiro no Kamikakushi', 2001, 125, N'Hayao Miyazaki', N'Ruhlar dünyasına sürüklenen küçük Chihiro, ailesini kurtarmak için bir hamamda çalışır.'),
(N'Komşum Totoro', N'Tonari no Totoro', 1988, 86, N'Hayao Miyazaki', N'Kırsala taşınan iki kız kardeş, ormandaki büyülü yaratık Totoro ile dost olur.'),
(N'Prenses Mononoke', N'Mononoke-hime', 1997, 134, N'Hayao Miyazaki', N'Lanetlenen genç bir savaşçı, orman tanrıları ile insanlar arasındaki savaşın ortasında kalır.'),
(N'Taksi Şoförü', N'Taxi Driver', 1976, 114, N'Martin Scorsese', N'Uykusuz bir savaş gazisi, New York gecelerinde taksi şoförlüğü yaparken yalnızlığa ve öfkeye gömülür.'),
(N'Sıkı Dostlar', N'Goodfellas', 1990, 145, N'Martin Scorsese', N'Bir gencin mafya dünyasındaki yükselişi ve çöküşü, gerçek bir hikâyeden uyarlanır.'),
(N'Baba', N'The Godfather', 1972, 175, N'Francis Ford Coppola', N'Corleone ailesinin reisi yaşlanırken, en küçük oğlu istemeden ailenin başına geçer.'),
(N'Baba 2', N'The Godfather Part II', 1974, 202, N'Francis Ford Coppola', N'Michael Corleone''nin gücünü pekiştirmesi ile genç Vito''nun New York''taki yükselişi paralel anlatılır.'),
(N'Kıyamet', N'Apocalypse Now', 1979, 147, N'Francis Ford Coppola', N'Vietnam Savaşı''nda bir yüzbaşı, kontrolden çıkmış bir albayı bulmak için nehir boyunca ilerler.'),
(N'Parazit', N'Gisaengchung', 2019, 132, N'Bong Joon-ho', N'Yoksul bir aile, zengin bir ailenin evine tek tek sızarak sınıf çatışmasını gün yüzüne çıkarır.'),
(N'Cinayet Günlüğü', N'Salinui Chueok', 2003, 131, N'Bong Joon-ho', N'1980''lerin Güney Kore''sinde iki dedektif, bir seri katilin izini sürmeye çalışır.'),
(N'Geliş', N'Arrival', 2016, 116, N'Denis Villeneuve', N'Bir dilbilimci, Dünya''ya gelen uzaylılarla iletişim kurarken zaman algısını yeniden keşfeder.'),
(N'Bıçak Sırtı 2049', N'Blade Runner 2049', 2017, 164, N'Denis Villeneuve', N'Genç bir avcı, toplumu altüst edebilecek gömülü bir sırrın peşine düşer.'),
(N'Dune: Çöl Gezegeni', N'Dune', 2021, 155, N'Denis Villeneuve', N'Genç Paul Atreides, ailesiyle birlikte evrenin en değerli kaynağına sahip çöl gezegenine gider.'),
(N'Dövüş Kulübü', N'Fight Club', 1999, 139, N'David Fincher', N'Uykusuzluk çeken bir beyaz yakalı, karizmatik bir sabun satıcısıyla yeraltı dövüş kulübü kurar.'),
(N'Yedi', N'Se7en', 1995, 127, N'David Fincher', N'İki dedektif, yedi ölümcül günahı temel alan bir seri katilin peşindedir.'),
(N'Sosyal Ağ', N'The Social Network', 2010, 120, N'David Fincher', N'Bir üniversite öğrencisinin kurduğu sosyal ağ, dostlukları ve davaları beraberinde getirir.'),
(N'Zodyak', N'Zodiac', 2007, 157, N'David Fincher', N'Bir karikatürist, gazeteci ve polis, yıllarca Zodyak katilinin kimliğini çözmeye uğraşır.'),
(N'Jaws', N'Jaws', 1975, 124, N'Steven Spielberg', N'Bir sahil kasabasında insanlara saldıran dev bir köpekbalığına karşı üç adam denize açılır.'),
(N'Schindler''in Listesi', N'Schindler''s List', 1993, 195, N'Steven Spielberg', N'Bir Alman iş insanı, Holokost sırasında yüzlerce Yahudi işçisini ölümden kurtarır.'),
(N'Yedi Samuray', N'Shichinin no Samurai', 1954, 207, N'Akira Kurosawa', N'Haydutlardan bıkan köylüler, köylerini korumak için yedi samuray tutar.'),
(N'Raşomon', N'Rashomon', 1950, 88, N'Akira Kurosawa', N'Ormanda işlenen bir suç, dört farklı tanığın birbirini tutmayan anlatımlarıyla aktarılır.'),
(N'Sapık', N'Psycho', 1960, 109, N'Alfred Hitchcock', N'Parayla kaçan bir sekreter, ıssız bir motelde tuhaf sahibiyle karşılaşır.'),
(N'Ölüm Korkusu', N'Vertigo', 1958, 128, N'Alfred Hitchcock', N'Yükseklik korkusu olan emekli bir dedektif, takip ettiği gizemli kadına takıntılı hale gelir.'),
(N'Yaratık', N'Alien', 1979, 117, N'Ridley Scott', N'Bir uzay gemisinin mürettebatı, gemiye sızan ölümcül bir yaratıkla mücadele eder.'),
(N'Gladyatör', N'Gladiator', 2000, 155, N'Ridley Scott', N'İhanete uğrayan Romalı bir general, gladyatör olarak arenada intikam peşine düşer.'),
(N'Bıçak Sırtı', N'Blade Runner', 1982, 117, N'Ridley Scott', N'Distopik Los Angeles''ta bir avcı, insanlardan ayırt edilemeyen kaçak replikantları arar.');

INSERT INTO dbo.Films (Title, OriginalTitle, ReleaseYear, DurationMinutes, Synopsis, PosterUrl, DirectorId, CreatedAt)
SELECT f.Title, f.OriginalTitle, f.ReleaseYear, f.DurationMinutes, f.Synopsis, NULL, d.DirectorId, '2025-09-01T10:00:00'
FROM @f f
INNER JOIN dbo.Directors d ON d.FullName = f.Director;
GO

/* ---------- Film - Tür ilişkileri ---------- */
DECLARE @fg TABLE (Title NVARCHAR(200), GenreName NVARCHAR(50));
INSERT INTO @fg VALUES
(N'Başlangıç', N'Bilim Kurgu'), (N'Başlangıç', N'Aksiyon'), (N'Başlangıç', N'Gerilim'),
(N'Kara Şövalye', N'Aksiyon'), (N'Kara Şövalye', N'Suç'), (N'Kara Şövalye', N'Dram'),
(N'Yıldızlararası', N'Bilim Kurgu'), (N'Yıldızlararası', N'Dram'), (N'Yıldızlararası', N'Macera'),
(N'Akıl Defteri', N'Gizem'), (N'Akıl Defteri', N'Gerilim'),
(N'Oppenheimer', N'Biyografi'), (N'Oppenheimer', N'Dram'), (N'Oppenheimer', N'Tarih'),
(N'2001: Uzay Macerası', N'Bilim Kurgu'), (N'2001: Uzay Macerası', N'Macera'),
(N'Cinnet', N'Korku'), (N'Cinnet', N'Dram'),
(N'Otomatik Portakal', N'Suç'), (N'Otomatik Portakal', N'Bilim Kurgu'), (N'Otomatik Portakal', N'Dram'),
(N'Ucuz Roman', N'Suç'), (N'Ucuz Roman', N'Dram'),
(N'Kill Bill: Vol. 1', N'Aksiyon'), (N'Kill Bill: Vol. 1', N'Suç'),
(N'Zincirsiz', N'Western'), (N'Zincirsiz', N'Dram'),
(N'Soysuzlar Çetesi', N'Savaş'), (N'Soysuzlar Çetesi', N'Macera'), (N'Soysuzlar Çetesi', N'Dram'),
(N'Kış Uykusu', N'Dram'),
(N'Bir Zamanlar Anadolu''da', N'Dram'), (N'Bir Zamanlar Anadolu''da', N'Suç'),
(N'Ahlat Ağacı', N'Dram'),
(N'Uzak', N'Dram'),
(N'Ruhların Kaçışı', N'Animasyon'), (N'Ruhların Kaçışı', N'Fantastik'), (N'Ruhların Kaçışı', N'Macera'),
(N'Komşum Totoro', N'Animasyon'), (N'Komşum Totoro', N'Fantastik'),
(N'Prenses Mononoke', N'Animasyon'), (N'Prenses Mononoke', N'Fantastik'), (N'Prenses Mononoke', N'Macera'),
(N'Taksi Şoförü', N'Suç'), (N'Taksi Şoförü', N'Dram'),
(N'Sıkı Dostlar', N'Suç'), (N'Sıkı Dostlar', N'Biyografi'), (N'Sıkı Dostlar', N'Dram'),
(N'Baba', N'Suç'), (N'Baba', N'Dram'),
(N'Baba 2', N'Suç'), (N'Baba 2', N'Dram'),
(N'Kıyamet', N'Savaş'), (N'Kıyamet', N'Dram'),
(N'Parazit', N'Gerilim'), (N'Parazit', N'Komedi'), (N'Parazit', N'Dram'),
(N'Cinayet Günlüğü', N'Suç'), (N'Cinayet Günlüğü', N'Gizem'), (N'Cinayet Günlüğü', N'Gerilim'),
(N'Geliş', N'Bilim Kurgu'), (N'Geliş', N'Dram'), (N'Geliş', N'Gizem'),
(N'Bıçak Sırtı 2049', N'Bilim Kurgu'), (N'Bıçak Sırtı 2049', N'Dram'),
(N'Dune: Çöl Gezegeni', N'Bilim Kurgu'), (N'Dune: Çöl Gezegeni', N'Macera'),
(N'Dövüş Kulübü', N'Dram'),
(N'Yedi', N'Suç'), (N'Yedi', N'Gizem'), (N'Yedi', N'Gerilim'),
(N'Sosyal Ağ', N'Biyografi'), (N'Sosyal Ağ', N'Dram'),
(N'Zodyak', N'Suç'), (N'Zodyak', N'Gizem'), (N'Zodyak', N'Gerilim'),
(N'Jaws', N'Macera'), (N'Jaws', N'Gerilim'),
(N'Schindler''in Listesi', N'Biyografi'), (N'Schindler''in Listesi', N'Dram'), (N'Schindler''in Listesi', N'Tarih'),
(N'Yedi Samuray', N'Aksiyon'), (N'Yedi Samuray', N'Dram'),
(N'Raşomon', N'Suç'), (N'Raşomon', N'Dram'), (N'Raşomon', N'Gizem'),
(N'Sapık', N'Korku'), (N'Sapık', N'Gizem'), (N'Sapık', N'Gerilim'),
(N'Ölüm Korkusu', N'Gizem'), (N'Ölüm Korkusu', N'Gerilim'),
(N'Yaratık', N'Korku'), (N'Yaratık', N'Bilim Kurgu'),
(N'Gladyatör', N'Aksiyon'), (N'Gladyatör', N'Macera'), (N'Gladyatör', N'Dram'),
(N'Bıçak Sırtı', N'Bilim Kurgu'), (N'Bıçak Sırtı', N'Gerilim');

INSERT INTO dbo.FilmGenres (FilmId, GenreId)
SELECT f.FilmId, g.GenreId
FROM @fg x
INNER JOIN dbo.Films  f ON f.Title = x.Title
INNER JOIN dbo.Genres g ON g.GenreName = x.GenreName;
GO

/* ---------- Günlük kayıtları (30 log) ---------- */
DECLARE @l TABLE (Username NVARCHAR(30), Title NVARCHAR(200), WatchedDate DATE, Rating DECIMAL(2,1), ReviewText NVARCHAR(2000), IsRewatch BIT, ContainsSpoiler BIT);
INSERT INTO @l VALUES
(N'sng', N'Başlangıç', '2025-10-04', 4.5, N'Katmanlı kurgusu hâlâ etkileyici. Müzik muazzam.', 1, 0),
(N'sng', N'Yıldızlararası', '2025-10-12', 5.0, N'Kütüphane sahnesinde baba-kız bağı her şeyi açıklıyor.', 0, 1),
(N'sng', N'Geliş', '2025-11-02', 4.5, N'Dil ve zaman üzerine çok zarif bir film.', 0, 0),
(N'sng', N'Bıçak Sırtı 2049', '2025-11-20', 4.0, N'Görüntü yönetimi inanılmaz, biraz uzun.', 0, 0),
(N'sng', N'Dune: Çöl Gezegeni', '2026-01-08', 4.0, N'Ses tasarımı ve ölçek etkileyici.', 0, 0),
(N'sng', N'Kış Uykusu', '2026-02-14', 4.5, N'Diyaloglar tiyatro oyunu gibi; sabır isteyen ama ödüllendiren bir film.', 0, 0),
(N'sng', N'2001: Uzay Macerası', '2026-03-21', 5.0, NULL, 0, 0),
(N'sng', N'Ruhların Kaçışı', '2026-05-30', 4.5, N'Her izleyişte yeni bir ayrıntı.', 1, 0),
(N'sng', N'Yaratık', '2026-08-15', 3.5, N'Atmosfer harika, temposu bugün için yavaş.', 0, 0),
(N'sng', N'Oppenheimer', '2026-11-28', 4.0, N'Kurgu temposu nefes aldırmıyor.', 0, 0),
(N'sng', N'Başlangıç', '2026-12-05', 4.5, N'Tekrar izledim, sonu hâlâ tartışmalı.', 1, 1),
(N'rcengel', N'Baba', '2025-10-20', 5.0, N'Sinema tarihinin zirvelerinden.', 0, 0),
(N'rcengel', N'Baba 2', '2025-10-27', 4.5, N'İki zaman çizgisi ustaca birleşiyor.', 0, 0),
(N'rcengel', N'Ucuz Roman', '2025-11-15', 4.5, N'Diyaloglar efsane, kurgu oyuncaklı.', 0, 0),
(N'rcengel', N'Sıkı Dostlar', '2025-12-01', 4.0, NULL, 0, 0),
(N'rcengel', N'Taksi Şoförü', '2026-01-17', 4.0, N'Yalnızlığın en rahatsız edici portresi.', 0, 0),
(N'rcengel', N'Yedi', '2026-02-02', 4.5, N'Final sahnesi akıldan çıkmıyor.', 0, 1),
(N'rcengel', N'Zodyak', '2026-04-11', 4.0, N'Takıntı üzerine sabırlı bir film.', 0, 0),
(N'rcengel', N'Cinayet Günlüğü', '2026-06-06', 4.5, NULL, 0, 0),
(N'rcengel', N'Parazit', '2026-09-19', 5.0, N'Tür değiştiren yapısı müthiş.', 0, 0),
(N'rcengel', N'Kara Şövalye', '2026-12-12', 4.5, N'Joker performansı unutulmaz.', 1, 0),
(N'mcetin', N'Komşum Totoro', '2025-12-20', 4.5, N'Saf bir sıcaklık.', 0, 0),
(N'mcetin', N'Prenses Mononoke', '2026-01-03', 5.0, N'Doğa ve insan çatışmasını taraf tutmadan anlatıyor.', 0, 0),
(N'mcetin', N'Ruhların Kaçışı', '2026-01-25', 5.0, NULL, 0, 0),
(N'mcetin', N'Bir Zamanlar Anadolu''da', '2026-03-08', 4.5, N'Bozkırdaki uzun gece sahnesi büyüleyici.', 0, 0),
(N'mcetin', N'Ahlat Ağacı', '2026-04-22', 4.0, N'Baba-oğul ilişkisi çok gerçek.', 0, 0),
(N'mcetin', N'Uzak', '2026-06-14', 3.5, NULL, 0, 0),
(N'mcetin', N'Raşomon', '2026-08-01', 4.0, N'Gerçeğin göreceliği üzerine kısa ve yoğun.', 0, 0),
(N'mcetin', N'Sapık', '2026-10-31', 4.5, N'Cadılar Bayramı klasiği.', 0, 1),
(N'mcetin', N'Yedi Samuray', '2026-12-18', 5.0, N'Üç buçuk saat su gibi aktı.', 0, 0),
(N'gorkemtsc', N'Jaws', '2026-03-10', 3.0, N'Eğlenceli ama beklentim yüksekti.', 0, 0);

INSERT INTO dbo.DiaryLogs (UserId, FilmId, WatchedDate, Rating, ReviewText, IsRewatch, ContainsSpoiler, CreatedAt)
SELECT u.UserId, f.FilmId, x.WatchedDate, x.Rating, x.ReviewText, x.IsRewatch, x.ContainsSpoiler,
       DATEADD(HOUR, 21, CAST(x.WatchedDate AS DATETIME2(0)))
FROM @l x
INNER JOIN dbo.Users u ON u.Username = x.Username
INNER JOIN dbo.Films f ON f.Title = x.Title;
GO

/* ---------- Watchlist ---------- */
DECLARE @w TABLE (Username NVARCHAR(30), Title NVARCHAR(200));
INSERT INTO @w VALUES
(N'sng', N'Baba'), (N'sng', N'Yedi Samuray'), (N'sng', N'Parazit'), (N'sng', N'Zodyak'),
(N'rcengel', N'Yıldızlararası'), (N'rcengel', N'Kış Uykusu'), (N'rcengel', N'Ruhların Kaçışı'),
(N'mcetin', N'Geliş'), (N'mcetin', N'Ölüm Korkusu'), (N'mcetin', N'Schindler''in Listesi'),
(N'gorkemtsc', N'Gladyatör');

INSERT INTO dbo.Watchlist (UserId, FilmId)
SELECT u.UserId, f.FilmId
FROM @w x
INNER JOIN dbo.Users u ON u.Username = x.Username
INNER JOIN dbo.Films f ON f.Title = x.Title;
GO

/* ---------- Beğeniler ---------- */
DECLARE @k TABLE (Username NVARCHAR(30), Title NVARCHAR(200));
INSERT INTO @k VALUES
(N'sng', N'Yıldızlararası'), (N'sng', N'2001: Uzay Macerası'), (N'sng', N'Geliş'), (N'sng', N'Kış Uykusu'), (N'sng', N'Başlangıç'),
(N'rcengel', N'Baba'), (N'rcengel', N'Parazit'), (N'rcengel', N'Yedi'), (N'rcengel', N'Ucuz Roman'),
(N'mcetin', N'Prenses Mononoke'), (N'mcetin', N'Ruhların Kaçışı'), (N'mcetin', N'Yedi Samuray'), (N'mcetin', N'Bir Zamanlar Anadolu''da'),
(N'gorkemtsc', N'Jaws');

INSERT INTO dbo.FilmLikes (UserId, FilmId)
SELECT u.UserId, f.FilmId
FROM @k x
INNER JOIN dbo.Users u ON u.Username = x.Username
INNER JOIN dbo.Films f ON f.Title = x.Title;
GO

/* ---------- Özel listeler ve liste öğeleri ---------- */
INSERT INTO dbo.UserLists (UserId, ListName, Description, IsPublic)
SELECT UserId, N'Zihin Büken Bilim Kurgular', N'Bittikten sonra da düşündüren filmler.', 1 FROM dbo.Users WHERE Username = N'sng'
UNION ALL
SELECT UserId, N'Hafta Sonu Planı', N'Kendime not: sırayla izlenecekler.', 0 FROM dbo.Users WHERE Username = N'sng'
UNION ALL
SELECT UserId, N'Suç Klasikleri', N'Mafya ve dedektif filmlerinin en iyileri.', 1 FROM dbo.Users WHERE Username = N'rcengel'
UNION ALL
SELECT UserId, N'Nuri Bilge Ceylan Seçkisi', N'Anadolu''nun sessiz hikâyeleri.', 1 FROM dbo.Users WHERE Username = N'mcetin';

DECLARE @li TABLE (Username NVARCHAR(30), ListName NVARCHAR(100), Title NVARCHAR(200), Position INT);
INSERT INTO @li VALUES
(N'sng', N'Zihin Büken Bilim Kurgular', N'2001: Uzay Macerası', 1),
(N'sng', N'Zihin Büken Bilim Kurgular', N'Başlangıç', 2),
(N'sng', N'Zihin Büken Bilim Kurgular', N'Geliş', 3),
(N'sng', N'Zihin Büken Bilim Kurgular', N'Bıçak Sırtı', 4),
(N'sng', N'Hafta Sonu Planı', N'Baba', 1),
(N'sng', N'Hafta Sonu Planı', N'Yedi Samuray', 2),
(N'rcengel', N'Suç Klasikleri', N'Baba', 1),
(N'rcengel', N'Suç Klasikleri', N'Sıkı Dostlar', 2),
(N'rcengel', N'Suç Klasikleri', N'Ucuz Roman', 3),
(N'rcengel', N'Suç Klasikleri', N'Yedi', 4),
(N'rcengel', N'Suç Klasikleri', N'Cinayet Günlüğü', 5),
(N'mcetin', N'Nuri Bilge Ceylan Seçkisi', N'Uzak', 1),
(N'mcetin', N'Nuri Bilge Ceylan Seçkisi', N'Bir Zamanlar Anadolu''da', 2),
(N'mcetin', N'Nuri Bilge Ceylan Seçkisi', N'Kış Uykusu', 3),
(N'mcetin', N'Nuri Bilge Ceylan Seçkisi', N'Ahlat Ağacı', 4);

INSERT INTO dbo.ListItems (ListId, FilmId, Position)
SELECT ul.ListId, f.FilmId, x.Position
FROM @li x
INNER JOIN dbo.Users u      ON u.Username = x.Username
INNER JOIN dbo.UserLists ul ON ul.UserId = u.UserId AND ul.ListName = x.ListName
INNER JOIN dbo.Films f      ON f.Title = x.Title;
GO

/* ---------- Özet kontrol ---------- */
SELECT N'Roles' AS Tablo, COUNT(*) AS Adet FROM dbo.Roles
UNION ALL SELECT N'Users', COUNT(*) FROM dbo.Users
UNION ALL SELECT N'Directors', COUNT(*) FROM dbo.Directors
UNION ALL SELECT N'Genres', COUNT(*) FROM dbo.Genres
UNION ALL SELECT N'Films', COUNT(*) FROM dbo.Films
UNION ALL SELECT N'FilmGenres', COUNT(*) FROM dbo.FilmGenres
UNION ALL SELECT N'DiaryLogs', COUNT(*) FROM dbo.DiaryLogs
UNION ALL SELECT N'Watchlist', COUNT(*) FROM dbo.Watchlist
UNION ALL SELECT N'FilmLikes', COUNT(*) FROM dbo.FilmLikes
UNION ALL SELECT N'UserLists', COUNT(*) FROM dbo.UserLists
UNION ALL SELECT N'ListItems', COUNT(*) FROM dbo.ListItems;
GO

PRINT N'Cinechive örnek verileri yüklendi.';
GO

SET NOEXEC OFF;
GO
