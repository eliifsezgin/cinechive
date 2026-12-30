using System.Data;
using Cinechive.Models;
using Cinechive.ViewModels;
using Microsoft.Data.SqlClient;

namespace Cinechive.Data
{
    /// <summary>Films ve FilmGenres tablolarına ait SQL işlemleri.</summary>
    public class FilmRepository
    {
        private readonly DbHelper _db;

        public FilmRepository(DbHelper db)
        {
            _db = db;
        }

        // Sıralama BEYAZ LİSTESİ: yalnızca bu sabit ifadeler ORDER BY'a eklenebilir.
        private static readonly Dictionary<string, string> FilmSorts = new(StringComparer.OrdinalIgnoreCase)
        {
            ["popular"] = "LogCount DESC, f.Title ASC",
            ["title"] = "f.Title ASC",
            ["title_desc"] = "f.Title DESC",
            ["year"] = "f.ReleaseYear ASC, f.Title ASC",
            ["year_desc"] = "f.ReleaseYear DESC, f.Title ASC",
            ["rating"] = "ISNULL(s.AvgRating, 0) DESC, LogCount DESC",
            ["created_desc"] = "f.CreatedAt DESC, f.FilmId DESC"
        };

        public static IReadOnlyCollection<string> AllowedSorts => FilmSorts.Keys;

        // Arama/filtre koşulları: her değer parametre, NULL ise filtre devre dışı
        // Metin araması Türkçe harf/aksan duyarsız: sütunlar SqlHelper.FoldSql ile, @q de C#'ta SqlHelper.Fold ile sadeleştirilir
        private static readonly string FilmWhere = @"
WHERE (@q IS NULL OR " + SqlHelper.FoldSql("f.Title") + " LIKE @q OR " + SqlHelper.FoldSql("ISNULL(f.OriginalTitle, N'')") + " LIKE @q OR " + SqlHelper.FoldSql("d.FullName") + @" LIKE @q)
  AND (@genreId IS NULL OR EXISTS (SELECT 1 FROM dbo.FilmGenres fg WHERE fg.FilmId = f.FilmId AND fg.GenreId = @genreId))
  AND (@directorId IS NULL OR f.DirectorId = @directorId)
  AND (@yearFrom IS NULL OR f.ReleaseYear >= @yearFrom)
  AND (@yearTo IS NULL OR f.ReleaseYear <= @yearTo)";

        /// <summary>
        /// Film arama: INNER JOIN (yönetmen), LEFT JOIN + GROUP BY alt sorgusu (ortalama puan, log sayısı),
        /// türler için ilişkili alt sorgu (STRING_AGG), ORDER BY beyaz liste, OFFSET/FETCH sayfalama.
        /// </summary>
        public async Task<PagedResult<FilmListItem>> SearchAsync(FilmFilter filter)
        {
            int page = PagedResult<FilmListItem>.NormalizePage(filter.Page);
            string orderBy = FilmSorts.TryGetValue(filter.Sort ?? "", out var s) ? s : FilmSorts["popular"];

            string countSql = @"
SELECT COUNT(*)
FROM dbo.Films f
INNER JOIN dbo.Directors d ON d.DirectorId = f.DirectorId" + FilmWhere;

            string pageSql = @"
SELECT f.FilmId, f.Title, f.OriginalTitle, f.ReleaseYear, f.DurationMinutes, f.CreatedAt, f.PosterUrl,
       d.FullName AS DirectorName,
       s.AvgRating,
       ISNULL(s.LogCount, 0) AS LogCount,
       (SELECT STRING_AGG(g.GenreName, N', ') WITHIN GROUP (ORDER BY g.GenreName)
          FROM dbo.FilmGenres fg INNER JOIN dbo.Genres g ON g.GenreId = fg.GenreId
         WHERE fg.FilmId = f.FilmId) AS GenreNames
FROM dbo.Films f
INNER JOIN dbo.Directors d ON d.DirectorId = f.DirectorId
LEFT JOIN (SELECT FilmId, AVG(CAST(Rating AS DECIMAL(4,2))) AS AvgRating, COUNT(*) AS LogCount
             FROM dbo.DiaryLogs
            GROUP BY FilmId) s ON s.FilmId = f.FilmId" + FilmWhere + @"
ORDER BY " + orderBy + @"
OFFSET @offset ROWS FETCH NEXT @pageSize ROWS ONLY;";

            var (total, items) = await _db.QueryPagedAsync(countSql, pageSql, r => new FilmListItem
            {
                FilmId = r.GetInt("FilmId"),
                Title = r.GetStr("Title"),
                OriginalTitle = r.GetStrOrNull("OriginalTitle"),
                ReleaseYear = r.GetInt("ReleaseYear"),
                DurationMinutes = r.GetInt("DurationMinutes"),
                CreatedAt = r.GetDate("CreatedAt"),
                DirectorName = r.GetStr("DirectorName"),
                AvgRating = r.GetDecOrNull("AvgRating"),
                PosterUrl = r.GetStrOrNull("PosterUrl"),
                LogCount = r.GetInt("LogCount"),
                GenreNames = r.GetStrOrNull("GenreNames")
            },
                DbHelper.P("@q", SqlDbType.NVarChar, SqlHelper.FoldedContainsPattern(filter.Q), 220),
                DbHelper.P("@genreId", SqlDbType.Int, filter.GenreId),
                DbHelper.P("@directorId", SqlDbType.Int, filter.DirectorId),
                DbHelper.P("@yearFrom", SqlDbType.SmallInt, filter.YearFrom),
                DbHelper.P("@yearTo", SqlDbType.SmallInt, filter.YearTo),
                DbHelper.P("@offset", SqlDbType.Int, (page - 1) * filter.PageSize),
                DbHelper.P("@pageSize", SqlDbType.Int, filter.PageSize));

            return new PagedResult<FilmListItem>(items, total, page, filter.PageSize);
        }

        /// <summary>Tek film + yönetmen adı + türleri.</summary>
        public async Task<Film?> GetByIdAsync(int filmId)
        {
            const string sql = @"
SELECT f.FilmId, f.Title, f.OriginalTitle, f.ReleaseYear, f.DurationMinutes, f.Synopsis, f.PosterUrl,
       f.DirectorId, d.FullName AS DirectorName, f.CreatedAt, f.TmdbId
FROM dbo.Films f
INNER JOIN dbo.Directors d ON d.DirectorId = f.DirectorId
WHERE f.FilmId = @id;";
            Film? film = await _db.QueryFirstOrDefaultAsync(sql, r => new Film
            {
                FilmId = r.GetInt("FilmId"),
                Title = r.GetStr("Title"),
                OriginalTitle = r.GetStrOrNull("OriginalTitle"),
                ReleaseYear = r.GetInt("ReleaseYear"),
                DurationMinutes = r.GetInt("DurationMinutes"),
                Synopsis = r.GetStrOrNull("Synopsis"),
                PosterUrl = r.GetStrOrNull("PosterUrl"),
                DirectorId = r.GetInt("DirectorId"),
                DirectorName = r.GetStr("DirectorName"),
                CreatedAt = r.GetDate("CreatedAt"),
                TmdbId = r.GetIntOrNull("TmdbId")
            }, DbHelper.P("@id", SqlDbType.Int, filmId));

            if (film != null)
            {
                film.Genres = await _db.QueryAsync(@"
SELECT g.GenreId, g.GenreName
FROM dbo.FilmGenres fg
INNER JOIN dbo.Genres g ON g.GenreId = fg.GenreId
WHERE fg.FilmId = @id
ORDER BY g.GenreName;",
                    r => new Genre { GenreId = r.GetInt("GenreId"), GenreName = r.GetStr("GenreName") },
                    DbHelper.P("@id", SqlDbType.Int, filmId));
            }
            return film;
        }

        /// <summary>Film istatistikleri: ortalama puan, log, beğeni ve watchlist sayıları (alt sorgular).</summary>
        public async Task<(decimal? Avg, int Logs, int Likes, int Watchlist)> GetStatsAsync(int filmId)
        {
            const string sql = @"
SELECT (SELECT AVG(CAST(Rating AS DECIMAL(4,2))) FROM dbo.DiaryLogs WHERE FilmId = @id) AS AvgRating,
       (SELECT COUNT(*) FROM dbo.DiaryLogs WHERE FilmId = @id) AS LogCount,
       (SELECT COUNT(*) FROM dbo.FilmLikes WHERE FilmId = @id) AS LikeCount,
       (SELECT COUNT(*) FROM dbo.Watchlist WHERE FilmId = @id) AS WatchlistCount;";
            var list = await _db.QueryAsync(sql,
                r => (r.GetDecOrNull("AvgRating"), r.GetInt("LogCount"), r.GetInt("LikeCount"), r.GetInt("WatchlistCount")),
                DbHelper.P("@id", SqlDbType.Int, filmId));
            return list.Count == 0 ? (null, 0, 0, 0) : list[0];
        }

        /// <summary>Puan dağılımı: GROUP BY Rating.</summary>
        public async Task<Dictionary<decimal, int>> GetRatingDistributionAsync(int filmId)
        {
            var rows = await _db.QueryAsync(
                "SELECT Rating, COUNT(*) AS Cnt FROM dbo.DiaryLogs WHERE FilmId = @id GROUP BY Rating ORDER BY Rating;",
                r => (Rating: r.GetDec("Rating"), Count: r.GetInt("Cnt")),
                DbHelper.P("@id", SqlDbType.Int, filmId));
            var result = new Dictionary<decimal, int>();
            for (int half = 1; half <= 10; half++)
            {
                result[half / 2m] = 0;
            }
            foreach (var row in rows)
            {
                result[row.Rating] = row.Count;
            }
            return result;
        }

        /// <summary>Aynı başlık + yıl ile başka film var mı? (mükerrer kontrolü, güncellemede kendisi hariç)</summary>
        public async Task<bool> ExistsAsync(string title, int releaseYear, int? excludeFilmId = null)
        {
            int count = await _db.ScalarAsync<int>(@"
SELECT COUNT(*) FROM dbo.Films
WHERE Title = @title AND ReleaseYear = @year AND (@excludeId IS NULL OR FilmId <> @excludeId);",
                DbHelper.P("@title", SqlDbType.NVarChar, title.Trim(), 200),
                DbHelper.P("@year", SqlDbType.SmallInt, releaseYear),
                DbHelper.P("@excludeId", SqlDbType.Int, excludeFilmId));
            return count > 0;
        }

        /// <summary>
        /// Film + türlerini TEK TRANSACTION içinde ekler. Herhangi bir adım hata verirse
        /// Rollback ile hiçbir kayıt eklenmemiş olur.
        /// </summary>
        public async Task<int> CreateAsync(FilmFormViewModel model)
        {
            await using SqlConnection connection = _db.CreateConnection();
            await connection.OpenAsync();
            await using SqlTransaction transaction = (SqlTransaction)await connection.BeginTransactionAsync();
            try
            {
                const string insertFilm = @"
INSERT INTO dbo.Films (Title, OriginalTitle, ReleaseYear, DurationMinutes, Synopsis, PosterUrl, DirectorId, TmdbId)
OUTPUT INSERTED.FilmId
VALUES (@title, @originalTitle, @year, @duration, @synopsis, @posterUrl, @directorId, @tmdbId);";
                int filmId;
                await using (var cmd = new SqlCommand(insertFilm, connection, transaction))
                {
                    AddFilmParameters(cmd, model);
                    filmId = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                }

                await InsertGenresAsync(connection, transaction, filmId, model.SelectedGenreIds);
                await transaction.CommitAsync();
                return filmId;
            }
            catch
            {
                await transaction.RollbackAsync();
                throw;
            }
        }

        /// <summary>Film bilgilerini günceller, türleri silip yeniden ekler (transaction).</summary>
        public async Task UpdateAsync(FilmFormViewModel model)
        {
            await using SqlConnection connection = _db.CreateConnection();
            await connection.OpenAsync();
            await using SqlTransaction transaction = (SqlTransaction)await connection.BeginTransactionAsync();
            try
            {
                const string updateFilm = @"
UPDATE dbo.Films
SET Title = @title, OriginalTitle = @originalTitle, ReleaseYear = @year, DurationMinutes = @duration,
    Synopsis = @synopsis, PosterUrl = @posterUrl, DirectorId = @directorId, TmdbId = @tmdbId
WHERE FilmId = @id;";
                await using (var cmd = new SqlCommand(updateFilm, connection, transaction))
                {
                    AddFilmParameters(cmd, model);
                    cmd.Parameters.Add(DbHelper.P("@id", SqlDbType.Int, model.FilmId));
                    await cmd.ExecuteNonQueryAsync();
                }

                await using (var del = new SqlCommand("DELETE FROM dbo.FilmGenres WHERE FilmId = @id;", connection, transaction))
                {
                    del.Parameters.Add(DbHelper.P("@id", SqlDbType.Int, model.FilmId));
                    await del.ExecuteNonQueryAsync();
                }

                await InsertGenresAsync(connection, transaction, model.FilmId, model.SelectedGenreIds);
                await transaction.CommitAsync();
            }
            catch
            {
                await transaction.RollbackAsync();
                throw;
            }
        }

        private static void AddFilmParameters(SqlCommand cmd, FilmFormViewModel model)
        {
            cmd.Parameters.Add(DbHelper.P("@title", SqlDbType.NVarChar, model.Title.Trim(), 200));
            cmd.Parameters.Add(DbHelper.P("@originalTitle", SqlDbType.NVarChar, string.IsNullOrWhiteSpace(model.OriginalTitle) ? null : model.OriginalTitle.Trim(), 200));
            cmd.Parameters.Add(DbHelper.P("@year", SqlDbType.SmallInt, model.ReleaseYear));
            cmd.Parameters.Add(DbHelper.P("@duration", SqlDbType.SmallInt, model.DurationMinutes));
            cmd.Parameters.Add(DbHelper.P("@synopsis", SqlDbType.NVarChar, string.IsNullOrWhiteSpace(model.Synopsis) ? null : model.Synopsis.Trim(), 1000));
            cmd.Parameters.Add(DbHelper.P("@posterUrl", SqlDbType.NVarChar, string.IsNullOrWhiteSpace(model.PosterUrl) ? null : model.PosterUrl.Trim(), 500));
            cmd.Parameters.Add(DbHelper.P("@directorId", SqlDbType.Int, model.DirectorId));
            cmd.Parameters.Add(DbHelper.P("@tmdbId", SqlDbType.Int, model.TmdbId));
        }

        /// <summary>Bu TMDB kimliği başka bir filme atanmış mı? (güncellemede kendisi hariç)</summary>
        public async Task<bool> TmdbIdExistsAsync(int tmdbId, int? excludeFilmId = null)
        {
            int count = await _db.ScalarAsync<int>(
                "SELECT COUNT(*) FROM dbo.Films WHERE TmdbId = @tmdbId AND (@excludeId IS NULL OR FilmId <> @excludeId);",
                DbHelper.P("@tmdbId", SqlDbType.Int, tmdbId),
                DbHelper.P("@excludeId", SqlDbType.Int, excludeFilmId));
            return count > 0;
        }

        /// <summary>TMDB kimliği olan film (TMDB'den eklerken "zaten var" kontrolü için).</summary>
        public Task<int> GetFilmIdByTmdbIdAsync(int tmdbId)
        {
            return _db.ScalarAsync<int>("SELECT FilmId FROM dbo.Films WHERE TmdbId = @tmdbId;",
                DbHelper.P("@tmdbId", SqlDbType.Int, tmdbId));
        }

        /// <summary>Toplu eşleştirme: TMDB kimliği boş olan filmler.</summary>
        public Task<List<PosterTarget>> GetFilmsWithoutTmdbIdAsync()
        {
            return _db.QueryAsync(
                "SELECT FilmId, Title, OriginalTitle, ReleaseYear, PosterUrl FROM dbo.Films WHERE TmdbId IS NULL ORDER BY FilmId;",
                r => new PosterTarget(r.GetInt("FilmId"), r.GetStr("Title"), r.GetStrOrNull("OriginalTitle"), r.GetInt("ReleaseYear"), r.GetStrOrNull("PosterUrl")));
        }

        /// <summary>Yalnızca TMDB kimliğini yazar; kimlik başka filmde varsa yazmaz (0 döner).</summary>
        public Task<int> SetTmdbIdAsync(int filmId, int tmdbId)
        {
            return _db.ExecuteAsync(@"
UPDATE dbo.Films SET TmdbId = @tmdbId
WHERE FilmId = @id AND TmdbId IS NULL
  AND NOT EXISTS (SELECT 1 FROM dbo.Films WHERE TmdbId = @tmdbId);",
                DbHelper.P("@tmdbId", SqlDbType.Int, tmdbId),
                DbHelper.P("@id", SqlDbType.Int, filmId));
        }

        /// <summary>
        /// Benzer filmler: her ortak tür 1 puan, aynı yönetmen 2 puan. En az 1 puan alan filmler,
        /// puana sonra ortalama kullanıcı puanına göre sıralanır.
        /// </summary>
        public Task<List<FilmListItem>> GetSimilarAsync(int filmId, int count)
        {
            const string sql = @"
WITH Scores AS (
    SELECT f.FilmId,
           (SELECT COUNT(*) FROM dbo.FilmGenres a
             INNER JOIN dbo.FilmGenres b ON b.GenreId = a.GenreId AND b.FilmId = @id
             WHERE a.FilmId = f.FilmId)
         + CASE WHEN f.DirectorId = (SELECT DirectorId FROM dbo.Films WHERE FilmId = @id) THEN 2 ELSE 0 END AS Score
    FROM dbo.Films f
    WHERE f.FilmId <> @id
)
SELECT TOP (@count) f.FilmId, f.Title, f.OriginalTitle, f.ReleaseYear, f.DurationMinutes, f.CreatedAt, f.PosterUrl,
       d.FullName AS DirectorName, s.Score,
       (SELECT AVG(CAST(l.Rating AS DECIMAL(4,2))) FROM dbo.DiaryLogs l WHERE l.FilmId = f.FilmId) AS AvgRating,
       (SELECT COUNT(*) FROM dbo.DiaryLogs l WHERE l.FilmId = f.FilmId) AS LogCount
FROM Scores s
INNER JOIN dbo.Films f ON f.FilmId = s.FilmId
INNER JOIN dbo.Directors d ON d.DirectorId = f.DirectorId
WHERE s.Score > 0
ORDER BY s.Score DESC, AvgRating DESC, f.Title;";
            return _db.QueryAsync(sql, r => new FilmListItem
            {
                FilmId = r.GetInt("FilmId"),
                Title = r.GetStr("Title"),
                OriginalTitle = r.GetStrOrNull("OriginalTitle"),
                ReleaseYear = r.GetInt("ReleaseYear"),
                DurationMinutes = r.GetInt("DurationMinutes"),
                CreatedAt = r.GetDate("CreatedAt"),
                DirectorName = r.GetStr("DirectorName"),
                AvgRating = r.GetDecOrNull("AvgRating"),
                PosterUrl = r.GetStrOrNull("PosterUrl"),
                LogCount = r.GetInt("LogCount")
            },
            DbHelper.P("@id", SqlDbType.Int, filmId),
            DbHelper.P("@count", SqlDbType.Int, count));
        }

        private static async Task InsertGenresAsync(SqlConnection connection, SqlTransaction transaction, int filmId, IEnumerable<int> genreIds)
        {
            foreach (int genreId in genreIds.Distinct())
            {
                await using var cmd = new SqlCommand(
                    "INSERT INTO dbo.FilmGenres (FilmId, GenreId) VALUES (@filmId, @genreId);", connection, transaction);
                cmd.Parameters.Add(DbHelper.P("@filmId", SqlDbType.Int, filmId));
                cmd.Parameters.Add(DbHelper.P("@genreId", SqlDbType.Int, genreId));
                await cmd.ExecuteNonQueryAsync();
            }
        }

        /// <summary>Silme onay ekranı için filme bağlı kayıt sayıları (alt sorgular).</summary>
        public async Task<FilmDeleteViewModel?> GetDeleteInfoAsync(int filmId)
        {
            Film? film = await GetByIdAsync(filmId);
            if (film == null)
            {
                return null;
            }
            const string sql = @"
SELECT (SELECT COUNT(*) FROM dbo.DiaryLogs WHERE FilmId = @id) AS LogCount,
       (SELECT COUNT(*) FROM dbo.Watchlist WHERE FilmId = @id) AS WatchlistCount,
       (SELECT COUNT(*) FROM dbo.FilmLikes WHERE FilmId = @id) AS LikeCount,
       (SELECT COUNT(*) FROM dbo.ListItems WHERE FilmId = @id) AS ListItemCount;";
            var rows = await _db.QueryAsync(sql, r => new FilmDeleteViewModel
            {
                Film = film,
                LogCount = r.GetInt("LogCount"),
                WatchlistCount = r.GetInt("WatchlistCount"),
                LikeCount = r.GetInt("LikeCount"),
                ListItemCount = r.GetInt("ListItemCount")
            }, DbHelper.P("@id", SqlDbType.Int, filmId));
            return rows.FirstOrDefault();
        }

        /// <summary>Filmi siler. Log, watchlist, beğeni, liste öğesi ve tür ilişkileri CASCADE ile silinir.</summary>
        public Task<int> DeleteAsync(int filmId)
        {
            // Film bir gecenin kazananıysa oylama yeniden açılır; sohbet mesajları cascade ile silinir, bildirimleri burada temizlenir
            return _db.ExecuteAsync(@"
SET XACT_ABORT ON;
BEGIN TRANSACTION;
UPDATE dbo.WatchParties SET Status = CASE WHEN Status = 1 THEN 0 ELSE Status END, WinnerFilmId = NULL, WasTie = 0 WHERE WinnerFilmId = @id;
DELETE n FROM dbo.Notifications n INNER JOIN dbo.FilmMessages m ON m.MessageId = n.MessageId WHERE m.FilmId = @id;
DELETE FROM dbo.Films WHERE FilmId = @id;
COMMIT;",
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
            return _db.QueryAsync(sql, MapShort);
        }

        public static FilmShortItem MapShort(SqlDataReader r) => new FilmShortItem
        {
            FilmId = r.GetInt("FilmId"),
            Title = r.GetStr("Title"),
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
       (SELECT STRING_AGG(g.GenreName, N', ') WITHIN GROUP (ORDER BY g.GenreName)
          FROM dbo.FilmGenres fg INNER JOIN dbo.Genres g ON g.GenreId = fg.GenreId
         WHERE fg.FilmId = f.FilmId) AS GenreNames
FROM dbo.Films f
INNER JOIN dbo.Directors d ON d.DirectorId = f.DirectorId
LEFT JOIN dbo.DiaryLogs l ON l.FilmId = f.FilmId
GROUP BY f.FilmId, f.Title, f.OriginalTitle, f.ReleaseYear, f.DurationMinutes, f.CreatedAt, f.PosterUrl, d.FullName
ORDER BY COUNT(l.LogId) DESC, f.Title;";
            return _db.QueryAsync(sql, r => new FilmListItem
            {
                FilmId = r.GetInt("FilmId"),
                Title = r.GetStr("Title"),
                OriginalTitle = r.GetStrOrNull("OriginalTitle"),
                ReleaseYear = r.GetInt("ReleaseYear"),
                DurationMinutes = r.GetInt("DurationMinutes"),
                CreatedAt = r.GetDate("CreatedAt"),
                DirectorName = r.GetStr("DirectorName"),
                AvgRating = r.GetDecOrNull("AvgRating"),
                PosterUrl = r.GetStrOrNull("PosterUrl"),
                LogCount = r.GetInt("LogCount"),
                GenreNames = r.GetStrOrNull("GenreNames")
            }, DbHelper.P("@count", SqlDbType.Int, count));
        }

        /// <summary>Ana sayfa afiş mozaiği: afişi olan filmlerden rastgele seçilmiş afiş adresleri.</summary>
        public Task<List<string>> GetRandomPosterUrlsAsync(int count)
        {
            return _db.QueryAsync(
                "SELECT TOP (@count) PosterUrl FROM dbo.Films WHERE PosterUrl IS NOT NULL AND PosterUrl <> N'' ORDER BY NEWID();",
                r => r.GetStr("PosterUrl"),
                DbHelper.P("@count", SqlDbType.Int, count));
        }

        /// <summary>Ana sayfadaki genel sayılar: film, aktif üye, log.</summary>
        public async Task<(int Films, int Members, int Logs)> GetSiteTotalsAsync()
        {
            const string sql = @"
SELECT (SELECT COUNT(*) FROM dbo.Films) AS Films,
       (SELECT COUNT(*) FROM dbo.Users WHERE IsActive = 1) AS Members,
       (SELECT COUNT(*) FROM dbo.DiaryLogs) AS Logs;";
            var row = await _db.QueryFirstOrDefaultAsync(sql, r => new int[] { r.GetInt("Films"), r.GetInt("Members"), r.GetInt("Logs") });
            return row == null ? (0, 0, 0) : (row[0], row[1], row[2]);
        }
    }
}
