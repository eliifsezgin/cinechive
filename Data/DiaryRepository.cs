using System.Data;
using Cinechive.Models;
using Cinechive.ViewModels;
using Microsoft.Data.SqlClient;

namespace Cinechive.Data
{
    /// <summary>
    /// DiaryLogs (günlük) SQL işlemleri. Kullanıcıya ait UPDATE/DELETE sorgularının hepsinde
    /// "WHERE LogId = @id AND UserId = @userId" vardır: başka kullanıcının kaydı değiştirilemez (IDOR koruması).
    /// </summary>
    public class DiaryRepository
    {
        private readonly DbHelper _db;

        public DiaryRepository(DbHelper db)
        {
            _db = db;
        }

        internal const string SelectLog = @"
SELECT l.LogId, l.UserId, u.Username, l.FilmId, f.Title AS FilmTitle, f.ReleaseYear, f.PosterUrl,
       l.WatchedDate, l.Rating, l.ReviewText, l.IsRewatch, l.ContainsSpoiler, l.CreatedAt, l.UpdatedAt
FROM dbo.DiaryLogs l
INNER JOIN dbo.Users u ON u.UserId = l.UserId
INNER JOIN dbo.Films f ON f.FilmId = l.FilmId";

        public static DiaryLog Map(SqlDataReader r) => new DiaryLog
        {
            LogId = r.GetInt("LogId"),
            UserId = r.GetInt("UserId"),
            Username = r.GetStr("Username"),
            FilmId = r.GetInt("FilmId"),
            FilmTitle = r.GetStr("FilmTitle"),
            ReleaseYear = r.GetInt("ReleaseYear"),
            PosterUrl = r.GetStrOrNull("PosterUrl"),
            WatchedDate = r.GetDate("WatchedDate"),
            Rating = r.GetDec("Rating"),
            ReviewText = r.GetStrOrNull("ReviewText"),
            IsRewatch = r.GetBool("IsRewatch"),
            ContainsSpoiler = r.GetBool("ContainsSpoiler"),
            CreatedAt = r.GetDate("CreatedAt"),
            UpdatedAt = r.GetDateOrNull("UpdatedAt")
        };

        /// <summary>Aynı kullanıcı + film + tarih için log var mı? (rewatch farklı tarihle serbest)</summary>
        public async Task<bool> ExistsSameDateAsync(int userId, int filmId, DateTime watchedDate, int? excludeLogId = null)
        {
            int count = await _db.ScalarAsync<int>(@"
SELECT COUNT(*) FROM dbo.DiaryLogs
WHERE UserId = @userId AND FilmId = @filmId AND WatchedDate = @date
  AND (@excludeId IS NULL OR LogId <> @excludeId);",
                DbHelper.P("@userId", SqlDbType.Int, userId),
                DbHelper.P("@filmId", SqlDbType.Int, filmId),
                DbHelper.P("@date", SqlDbType.Date, watchedDate.Date),
                DbHelper.P("@excludeId", SqlDbType.Int, excludeLogId));
            return count > 0;
        }

        // Özel anı alanları: hepsi boşsa satır açılmaz
        private const string InsertMemorySql = @"
INSERT INTO dbo.LogMemories (LogId, Company, Place, Mood, Note)
SELECT @id, @company, @place, @mood, @memoryNote
WHERE COALESCE(@company, @place, @memoryNote) IS NOT NULL OR @mood IS NOT NULL;";

        public async Task<int> CreateAsync(int userId, int filmId, DateTime watchedDate, decimal rating, string? review, bool isRewatch, bool spoiler, LogMemory memory)
        {
            const string sql = @"
SET NOCOUNT ON; SET XACT_ABORT ON;
BEGIN TRANSACTION;
INSERT INTO dbo.DiaryLogs (UserId, FilmId, WatchedDate, Rating, ReviewText, IsRewatch, ContainsSpoiler)
VALUES (@userId, @filmId, @date, @rating, @review, @rewatch, @spoiler);
DECLARE @id INT = CAST(SCOPE_IDENTITY() AS INT);" + InsertMemorySql + @"
COMMIT;
SELECT @id;";
            return await _db.ScalarAsync<int>(sql,
                DbHelper.P("@userId", SqlDbType.Int, userId),
                DbHelper.P("@filmId", SqlDbType.Int, filmId),
                DbHelper.P("@date", SqlDbType.Date, watchedDate.Date),
                DbHelper.Dec("@rating", rating, 2, 1),
                DbHelper.P("@review", SqlDbType.NVarChar, string.IsNullOrWhiteSpace(review) ? null : review.Trim(), 2000),
                DbHelper.P("@rewatch", SqlDbType.Bit, isRewatch),
                DbHelper.P("@company", SqlDbType.NVarChar, memory.Company, 150),
                DbHelper.P("@place", SqlDbType.NVarChar, memory.Place, 100),
                DbHelper.P("@mood", SqlDbType.TinyInt, memory.Mood),
                DbHelper.P("@memoryNote", SqlDbType.NVarChar, memory.Note, 500),
                DbHelper.P("@spoiler", SqlDbType.Bit, spoiler));
        }

        /// <summary>Log güncelleme. WHERE LogId AND UserId: yalnızca sahibi güncelleyebilir. Etkilenen satır 0 ise kayıt kullanıcıya ait değildir.</summary>
        public Task<int> UpdateAsync(int logId, int userId, DateTime watchedDate, decimal rating, string? review, bool isRewatch, bool spoiler, LogMemory memory)
        {
            const string sql = @"
SET NOCOUNT ON; SET XACT_ABORT ON;
BEGIN TRANSACTION;
UPDATE dbo.DiaryLogs
SET WatchedDate = @date, Rating = @rating, ReviewText = @review, IsRewatch = @rewatch,
    ContainsSpoiler = @spoiler, UpdatedAt = SYSDATETIME()
WHERE LogId = @id AND UserId = @userId;
DECLARE @n INT = @@ROWCOUNT;
IF @n = 1
BEGIN
    DELETE FROM dbo.LogMemories WHERE LogId = @id;" + InsertMemorySql + @"
END
COMMIT;
SELECT @n;";
            return _db.ScalarAsync<int>(sql,
                DbHelper.P("@date", SqlDbType.Date, watchedDate.Date),
                DbHelper.Dec("@rating", rating, 2, 1),
                DbHelper.P("@review", SqlDbType.NVarChar, string.IsNullOrWhiteSpace(review) ? null : review.Trim(), 2000),
                DbHelper.P("@rewatch", SqlDbType.Bit, isRewatch),
                DbHelper.P("@company", SqlDbType.NVarChar, memory.Company, 150),
                DbHelper.P("@place", SqlDbType.NVarChar, memory.Place, 100),
                DbHelper.P("@mood", SqlDbType.TinyInt, memory.Mood),
                DbHelper.P("@memoryNote", SqlDbType.NVarChar, memory.Note, 500),
                DbHelper.P("@spoiler", SqlDbType.Bit, spoiler),
                DbHelper.P("@id", SqlDbType.Int, logId),
                DbHelper.P("@userId", SqlDbType.Int, userId));
        }

        /// <summary>Log silme. WHERE LogId AND UserId (IDOR koruması).</summary>
        public Task<int> DeleteAsync(int logId, int userId)
        {
            return _db.ExecuteAsync("DELETE FROM dbo.DiaryLogs WHERE LogId = @id AND UserId = @userId;",
                DbHelper.P("@id", SqlDbType.Int, logId),
                DbHelper.P("@userId", SqlDbType.Int, userId));
        }

        /// <summary>Kullanıcının kendi logunu getirir; başkasınınsa null döner.</summary>
        public Task<DiaryLog?> GetForUserAsync(int logId, int userId)
        {
            return _db.QueryFirstOrDefaultAsync(SelectLog + " WHERE l.LogId = @id AND l.UserId = @userId;", Map,
                DbHelper.P("@id", SqlDbType.Int, logId),
                DbHelper.P("@userId", SqlDbType.Int, userId));
        }

        private static readonly Dictionary<string, string> DiarySorts = new(StringComparer.OrdinalIgnoreCase)
        {
            ["date_desc"] = "l.WatchedDate DESC, l.LogId DESC",
            ["date"] = "l.WatchedDate ASC, l.LogId ASC",
            ["rating_desc"] = "l.Rating DESC, l.WatchedDate DESC",
            ["rating"] = "l.Rating ASC, l.WatchedDate DESC",
            ["title"] = "f.Title ASC, l.WatchedDate DESC"
        };

        /// <summary>"Günlüğüm": yalnızca oturumdaki kullanıcının logları; arama, filtre, sıralama, sayfalama.</summary>
        public async Task<PagedResult<DiaryLog>> SearchForUserAsync(int userId, DiaryFilter filter)
        {
            int page = PagedResult<DiaryLog>.NormalizePage(filter.Page);
            string orderBy = DiarySorts.TryGetValue(filter.Sort ?? "", out var s) ? s : DiarySorts["date_desc"];
            const string where = @"
WHERE l.UserId = @userId
  AND (@q IS NULL OR f.Title LIKE @q OR f.OriginalTitle LIKE @q OR l.ReviewText LIKE @q)
  AND (@minRating IS NULL OR l.Rating >= @minRating)
  AND (@year IS NULL OR YEAR(l.WatchedDate) = @year)
  AND (@rewatch IS NULL OR l.IsRewatch = @rewatch)";

            string countSql = "SELECT COUNT(*) FROM dbo.DiaryLogs l INNER JOIN dbo.Films f ON f.FilmId = l.FilmId " + where;
            string pageSql = SelectLog + where + " ORDER BY " + orderBy + " OFFSET @offset ROWS FETCH NEXT @pageSize ROWS ONLY;";

            var (total, items) = await _db.QueryPagedAsync(countSql, pageSql, Map,
                DbHelper.P("@userId", SqlDbType.Int, userId),
                DbHelper.P("@q", SqlDbType.NVarChar, SqlHelper.ContainsPattern(filter.Q), 220),
                DbHelper.Dec("@minRating", filter.MinStars, 2, 1),
                DbHelper.P("@year", SqlDbType.Int, filter.Year),
                DbHelper.P("@rewatch", SqlDbType.Bit, filter.Rewatch),
                DbHelper.P("@offset", SqlDbType.Int, (page - 1) * filter.PageSize),
                DbHelper.P("@pageSize", SqlDbType.Int, filter.PageSize));
            return new PagedResult<DiaryLog>(items, total, page, filter.PageSize);
        }

        /// <summary>Kullanıcının log tuttuğu yıllar (filtre açılır listesi için).</summary>
        public Task<List<int>> GetYearsForUserAsync(int userId)
        {
            return _db.QueryAsync(
                "SELECT DISTINCT YEAR(WatchedDate) AS Y FROM dbo.DiaryLogs WHERE UserId = @userId ORDER BY Y DESC;",
                r => r.GetInt("Y"),
                DbHelper.P("@userId", SqlDbType.Int, userId));
        }

        public Task<List<DiaryLog>> GetRecentForUserAsync(int userId, int count)
        {
            return _db.QueryAsync(
                "SELECT TOP (@count) x.* FROM (" + SelectLog + " WHERE l.UserId = @userId) x ORDER BY x.WatchedDate DESC, x.LogId DESC;",
                Map,
                DbHelper.P("@count", SqlDbType.Int, count),
                DbHelper.P("@userId", SqlDbType.Int, userId));
        }

        public Task<List<DiaryLog>> GetRecentForFilmAsync(int filmId, int count)
        {
            return _db.QueryAsync(
                "SELECT TOP (@count) x.* FROM (" + SelectLog + " WHERE l.FilmId = @filmId) x ORDER BY x.CreatedAt DESC, x.LogId DESC;",
                Map,
                DbHelper.P("@count", SqlDbType.Int, count),
                DbHelper.P("@filmId", SqlDbType.Int, filmId));
        }

        public async Task<int> CountForUserAndFilmAsync(int userId, int filmId)
        {
            return await _db.ScalarAsync<int>("SELECT COUNT(*) FROM dbo.DiaryLogs WHERE UserId = @userId AND FilmId = @filmId;",
                DbHelper.P("@userId", SqlDbType.Int, userId),
                DbHelper.P("@filmId", SqlDbType.Int, filmId));
        }

        /// <summary>Film detayındaki incelemeler (yalnızca metni olan loglar), sayfalı.</summary>
        public async Task<PagedResult<DiaryLog>> GetReviewsForFilmAsync(int filmId, int page, int pageSize)
        {
            page = PagedResult<DiaryLog>.NormalizePage(page);
            const string where = " WHERE l.FilmId = @filmId AND l.ReviewText IS NOT NULL";
            string countSql = "SELECT COUNT(*) FROM dbo.DiaryLogs l" + where;
            string pageSql = SelectLog + where + " ORDER BY l.CreatedAt DESC, l.LogId DESC OFFSET @offset ROWS FETCH NEXT @pageSize ROWS ONLY;";
            var (total, items) = await _db.QueryPagedAsync(countSql, pageSql, Map,
                DbHelper.P("@filmId", SqlDbType.Int, filmId),
                DbHelper.P("@offset", SqlDbType.Int, (page - 1) * pageSize),
                DbHelper.P("@pageSize", SqlDbType.Int, pageSize));
            return new PagedResult<DiaryLog>(items, total, page, pageSize);
        }

        /// <summary>Admin moderasyon: tüm incelemeler; arama, spoiler ve puan filtresi, sayfalama.</summary>
        public async Task<PagedResult<DiaryLog>> SearchReviewsAsync(ReviewFilter filter)
        {
            int page = PagedResult<DiaryLog>.NormalizePage(filter.Page);
            const string where = @"
WHERE l.ReviewText IS NOT NULL
  AND (@q IS NULL OR l.ReviewText LIKE @q OR u.Username LIKE @q OR f.Title LIKE @q)
  AND (@spoiler IS NULL OR l.ContainsSpoiler = @spoiler)
  AND (@stars IS NULL OR FLOOR(l.Rating) = @stars)";
            string countSql = @"SELECT COUNT(*) FROM dbo.DiaryLogs l
INNER JOIN dbo.Users u ON u.UserId = l.UserId
INNER JOIN dbo.Films f ON f.FilmId = l.FilmId" + where;
            string pageSql = SelectLog + where + " ORDER BY l.CreatedAt DESC, l.LogId DESC OFFSET @offset ROWS FETCH NEXT @pageSize ROWS ONLY;";
            var (total, items) = await _db.QueryPagedAsync(countSql, pageSql, Map,
                DbHelper.P("@q", SqlDbType.NVarChar, SqlHelper.ContainsPattern(filter.Q), 220),
                DbHelper.P("@spoiler", SqlDbType.Bit, filter.Spoiler),
                DbHelper.P("@stars", SqlDbType.Int, filter.Stars),
                DbHelper.P("@offset", SqlDbType.Int, (page - 1) * filter.PageSize),
                DbHelper.P("@pageSize", SqlDbType.Int, filter.PageSize));
            return new PagedResult<DiaryLog>(items, total, page, filter.PageSize);
        }

        /// <summary>
        /// Admin moderasyonu: uygunsuz inceleme METNİNİ kaldırır, kullanıcının izleme kaydı ve puanı korunur.
        /// (Yalnızca [Authorize(Roles="Admin")] controller'ından çağrılır.)
        /// </summary>
        public Task<int> RemoveReviewByAdminAsync(int logId)
        {
            return _db.ExecuteAsync(
                "UPDATE dbo.DiaryLogs SET ReviewText = NULL, ContainsSpoiler = 0, UpdatedAt = SYSDATETIME() WHERE LogId = @id;",
                DbHelper.P("@id", SqlDbType.Int, logId));
        }

        /// <summary>Admin moderasyonu: log kaydını tamamen siler.</summary>
        public Task<int> DeleteByAdminAsync(int logId)
        {
            return _db.ExecuteAsync("DELETE FROM dbo.DiaryLogs WHERE LogId = @id;",
                DbHelper.P("@id", SqlDbType.Int, logId));
        }
    }
}
