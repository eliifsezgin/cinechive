using System.Data;
using Cinechive.Models;
using Cinechive.ViewModels;
using Microsoft.Data.SqlClient;

namespace Cinechive.Data
{
    /// <summary>
    /// Sosyal özellikler: UserFollows (takip), LogLikes (log beğenisi), LogComments (yorum)
    /// ve takip edilenlerin loglarından oluşan akış. Tüm değerler SqlParameter ile gönderilir.
    /// </summary>
    public class SocialRepository
    {
        private readonly DbHelper _db;

        public SocialRepository(DbHelper db)
        {
            _db = db;
        }

        // Log + beğeni/yorum sayaçları (ilişkili alt sorgular)
        private const string SelectLogWithCounts = @"
SELECT x.*,
       (SELECT COUNT(*) FROM dbo.LogLikes k    WHERE k.LogId = x.LogId) AS LikeCount,
       (SELECT COUNT(*) FROM dbo.LogComments c WHERE c.LogId = x.LogId) AS CommentCount
FROM (" + DiaryRepository.SelectLog + @") x";

        private static DiaryLog MapWithCounts(SqlDataReader r)
        {
            var log = DiaryRepository.Map(r);
            log.LikeCount = r.GetInt("LikeCount");
            log.CommentCount = r.GetInt("CommentCount");
            return log;
        }

        // ------------------------------------------------------------------ Takip

        public async Task<bool> IsFollowingAsync(int followerId, int followeeId)
        {
            int count = await _db.ScalarAsync<int>(
                "SELECT COUNT(*) FROM dbo.UserFollows WHERE FollowerId = @follower AND FolloweeId = @followee;",
                DbHelper.P("@follower", SqlDbType.Int, followerId),
                DbHelper.P("@followee", SqlDbType.Int, followeeId));
            return count > 0;
        }

        /// <summary>
        /// Takip et. Kendini takip etme ve aynı kişiyi ikinci kez takip etme engellenir;
        /// takip edilen kullanıcı aktif değilse satır eklenmez. Eklendiyse true döner.
        /// </summary>
        public async Task<bool> FollowAsync(int followerId, int followeeId)
        {
            if (followerId == followeeId)
            {
                return false;
            }
            const string sql = @"
INSERT INTO dbo.UserFollows (FollowerId, FolloweeId)
SELECT @follower, u.UserId
FROM dbo.Users u
WHERE u.UserId = @followee AND u.IsActive = 1
  AND NOT EXISTS (SELECT 1 FROM dbo.UserFollows WHERE FollowerId = @follower AND FolloweeId = @followee);
-- Takip gerçekten eklendiyse bildirim (aynı kişiden okunmamış takip bildirimi varsa tekrar eklenmez)
IF @@ROWCOUNT > 0
    INSERT INTO dbo.Notifications (UserId, ActorId, Type)
    SELECT @followee, @follower, 1
    WHERE NOT EXISTS (SELECT 1 FROM dbo.Notifications
                      WHERE UserId = @followee AND ActorId = @follower AND Type = 1 AND IsRead = 0);";
            int affected = await _db.ExecuteAsync(sql,
                DbHelper.P("@follower", SqlDbType.Int, followerId),
                DbHelper.P("@followee", SqlDbType.Int, followeeId));
            return affected > 0;
        }

        public Task<int> UnfollowAsync(int followerId, int followeeId)
        {
            // Takip bırakılınca henüz görülmemiş takip bildirimi de kaldırılır; dönen değer yalnızca takip satırıdır
            return _db.ScalarAsync<int>(@"
DELETE FROM dbo.UserFollows WHERE FollowerId = @follower AND FolloweeId = @followee;
DECLARE @n INT = @@ROWCOUNT;
DELETE FROM dbo.Notifications WHERE UserId = @followee AND ActorId = @follower AND Type = 1 AND IsRead = 0;
SELECT @n;",
                DbHelper.P("@follower", SqlDbType.Int, followerId),
                DbHelper.P("@followee", SqlDbType.Int, followeeId));
        }

        /// <summary>(takipçi sayısı, takip edilen sayısı) — yalnızca aktif hesaplar sayılır.</summary>
        public async Task<(int Followers, int Following)> GetFollowCountsAsync(int userId)
        {
            const string sql = @"
SELECT
  (SELECT COUNT(*) FROM dbo.UserFollows f INNER JOIN dbo.Users u ON u.UserId = f.FollowerId
   WHERE f.FolloweeId = @id AND u.IsActive = 1) AS Followers,
  (SELECT COUNT(*) FROM dbo.UserFollows f INNER JOIN dbo.Users u ON u.UserId = f.FolloweeId
   WHERE f.FollowerId = @id AND u.IsActive = 1) AS Following;";
            var row = await _db.QueryFirstOrDefaultAsync(sql,
                r => new int[] { r.GetInt("Followers"), r.GetInt("Following") },
                DbHelper.P("@id", SqlDbType.Int, userId));
            return row == null ? (0, 0) : (row[0], row[1]);
        }

        /// <summary>Takipçiler (followers=true) veya takip edilenler listesi, en yeni takip önce.</summary>
        public Task<List<FollowUserItem>> GetFollowListAsync(int userId, bool followers)
        {
            // İki sabit SQL'den biri seçilir; kullanıcı girdisi SQL metnine girmez.
            const string followersSql = @"
SELECT u.UserId, u.Username, u.FullName, u.AvatarUrl, f.FollowedAt
FROM dbo.UserFollows f INNER JOIN dbo.Users u ON u.UserId = f.FollowerId
WHERE f.FolloweeId = @id AND u.IsActive = 1
ORDER BY f.FollowedAt DESC;";
            const string followingSql = @"
SELECT u.UserId, u.Username, u.FullName, u.AvatarUrl, f.FollowedAt
FROM dbo.UserFollows f INNER JOIN dbo.Users u ON u.UserId = f.FolloweeId
WHERE f.FollowerId = @id AND u.IsActive = 1
ORDER BY f.FollowedAt DESC;";
            return _db.QueryAsync(followers ? followersSql : followingSql,
                r => new FollowUserItem
                {
                    UserId = r.GetInt("UserId"),
                    Username = r.GetStr("Username"),
                    FullName = r.GetStr("FullName"),
                    AvatarUrl = r.GetStrOrNull("AvatarUrl"),
                    FollowedAt = r.GetDate("FollowedAt")
                },
                DbHelper.P("@id", SqlDbType.Int, userId));
        }

        // ------------------------------------------------------------------ Akış

        /// <summary>Takip edilen (aktif) kullanıcıların logları, en yeni önce, sayfalı.</summary>
        public async Task<PagedResult<DiaryLog>> GetFeedAsync(int userId, int page, int pageSize)
        {
            page = PagedResult<DiaryLog>.NormalizePage(page);
            const string where = @"
WHERE x.UserId IN (SELECT f.FolloweeId FROM dbo.UserFollows f
                   INNER JOIN dbo.Users u ON u.UserId = f.FolloweeId
                   WHERE f.FollowerId = @userId AND u.IsActive = 1)";
            string countSql = "SELECT COUNT(*) FROM dbo.DiaryLogs x" + where;
            string pageSql = SelectLogWithCounts + where +
                " ORDER BY x.CreatedAt DESC, x.LogId DESC OFFSET @offset ROWS FETCH NEXT @pageSize ROWS ONLY;";
            var (total, items) = await _db.QueryPagedAsync(countSql, pageSql, MapWithCounts,
                DbHelper.P("@userId", SqlDbType.Int, userId),
                DbHelper.P("@offset", SqlDbType.Int, (page - 1) * pageSize),
                DbHelper.P("@pageSize", SqlDbType.Int, pageSize));
            return new PagedResult<DiaryLog>(items, total, page, pageSize);
        }

        /// <summary>Takip edilecek kişi önerileri: aktif, kendisi değil, henüz takip edilmeyen, en çok log tutanlar.</summary>
        public Task<List<FollowUserItem>> GetSuggestionsAsync(int userId, int count)
        {
            const string sql = @"
SELECT TOP (@count) u.UserId, u.Username, u.FullName, u.AvatarUrl, u.CreatedAt AS FollowedAt,
       (SELECT COUNT(*) FROM dbo.DiaryLogs d WHERE d.UserId = u.UserId) AS LogCount
FROM dbo.Users u
WHERE u.IsActive = 1 AND u.UserId <> @userId
  AND NOT EXISTS (SELECT 1 FROM dbo.UserFollows f WHERE f.FollowerId = @userId AND f.FolloweeId = u.UserId)
ORDER BY LogCount DESC, u.Username;";
            return _db.QueryAsync(sql,
                r => new FollowUserItem
                {
                    UserId = r.GetInt("UserId"),
                    Username = r.GetStr("Username"),
                    FullName = r.GetStr("FullName"),
                    AvatarUrl = r.GetStrOrNull("AvatarUrl"),
                    FollowedAt = r.GetDate("FollowedAt"),
                    LogCount = r.GetInt("LogCount")
                },
                DbHelper.P("@count", SqlDbType.Int, count),
                DbHelper.P("@userId", SqlDbType.Int, userId));
        }

        // ------------------------------------------------------------------ Log detayı

        /// <summary>Herkese açık log detayı (sahibi aktifse), sayaçlarla birlikte.</summary>
        public Task<DiaryLog?> GetLogAsync(int logId)
        {
            const string where = @"
WHERE x.LogId = @id
  AND EXISTS (SELECT 1 FROM dbo.Users u WHERE u.UserId = x.UserId AND u.IsActive = 1);";
            return _db.QueryFirstOrDefaultAsync(SelectLogWithCounts + where, MapWithCounts,
                DbHelper.P("@id", SqlDbType.Int, logId));
        }

        // ------------------------------------------------------------------ Log beğenileri

        public async Task<bool> IsLogLikedAsync(int userId, int logId)
        {
            int count = await _db.ScalarAsync<int>("SELECT COUNT(*) FROM dbo.LogLikes WHERE UserId = @userId AND LogId = @logId;",
                DbHelper.P("@userId", SqlDbType.Int, userId),
                DbHelper.P("@logId", SqlDbType.Int, logId));
            return count > 0;
        }

        /// <summary>Log beğen: log yoksa veya zaten beğenildiyse satır eklenmez.</summary>
        public async Task<bool> LikeLogAsync(int userId, int logId)
        {
            const string sql = @"
INSERT INTO dbo.LogLikes (UserId, LogId)
SELECT @userId, l.LogId FROM dbo.DiaryLogs l
WHERE l.LogId = @logId
  AND NOT EXISTS (SELECT 1 FROM dbo.LogLikes WHERE UserId = @userId AND LogId = @logId);
-- Beğeni eklendiyse log sahibine bildirim (kendi logunu beğenene bildirim gitmez)
IF @@ROWCOUNT > 0
    INSERT INTO dbo.Notifications (UserId, ActorId, Type, LogId)
    SELECT l.UserId, @userId, 2, l.LogId FROM dbo.DiaryLogs l
    WHERE l.LogId = @logId AND l.UserId <> @userId
      AND NOT EXISTS (SELECT 1 FROM dbo.Notifications
                      WHERE UserId = l.UserId AND ActorId = @userId AND Type = 2 AND LogId = @logId AND IsRead = 0);";
            return await _db.ExecuteAsync(sql,
                DbHelper.P("@userId", SqlDbType.Int, userId),
                DbHelper.P("@logId", SqlDbType.Int, logId)) > 0;
        }

        public Task<int> UnlikeLogAsync(int userId, int logId)
        {
            return _db.ScalarAsync<int>(@"
DELETE FROM dbo.LogLikes WHERE UserId = @userId AND LogId = @logId;
DECLARE @n INT = @@ROWCOUNT;
DELETE FROM dbo.Notifications WHERE ActorId = @userId AND Type = 2 AND LogId = @logId AND IsRead = 0;
SELECT @n;",
                DbHelper.P("@userId", SqlDbType.Int, userId),
                DbHelper.P("@logId", SqlDbType.Int, logId));
        }

        // ------------------------------------------------------------------ Yorumlar

        public Task<List<LogComment>> GetCommentsAsync(int logId)
        {
            const string sql = @"
SELECT c.CommentId, c.LogId, c.UserId, u.Username, u.FullName, u.AvatarUrl, c.CommentText, c.CreatedAt
FROM dbo.LogComments c
INNER JOIN dbo.Users u ON u.UserId = c.UserId
WHERE c.LogId = @logId AND u.IsActive = 1
ORDER BY c.CreatedAt, c.CommentId;";
            return _db.QueryAsync(sql,
                r => new LogComment
                {
                    CommentId = r.GetInt("CommentId"),
                    LogId = r.GetInt("LogId"),
                    UserId = r.GetInt("UserId"),
                    Username = r.GetStr("Username"),
                    FullName = r.GetStr("FullName"),
                    AvatarUrl = r.GetStrOrNull("AvatarUrl"),
                    CommentText = r.GetStr("CommentText"),
                    CreatedAt = r.GetDate("CreatedAt")
                },
                DbHelper.P("@logId", SqlDbType.Int, logId));
        }

        /// <summary>
        /// Yorum ekler. Aynı kullanıcının aynı loga son 1 dakika içinde birebir aynı metni
        /// tekrar göndermesi (çift tıklama) engellenir. Eklenen yorumun Id'si, eklenmediyse 0 döner.
        /// </summary>
        public async Task<int> AddCommentAsync(int logId, int userId, string text)
        {
            const string sql = @"
DECLARE @ids TABLE (CommentId INT);
INSERT INTO dbo.LogComments (LogId, UserId, CommentText)
OUTPUT INSERTED.CommentId INTO @ids
SELECT l.LogId, @userId, @text FROM dbo.DiaryLogs l
WHERE l.LogId = @logId
  AND NOT EXISTS (SELECT 1 FROM dbo.LogComments c
                  WHERE c.LogId = @logId AND c.UserId = @userId AND c.CommentText = @text
                    AND c.CreatedAt > DATEADD(MINUTE, -1, SYSDATETIME()));
-- Yorum eklendiyse log sahibine bildirim (kendi loguna yorum yapana gitmez)
INSERT INTO dbo.Notifications (UserId, ActorId, Type, LogId, CommentId)
SELECT l.UserId, @userId, 3, l.LogId, i.CommentId
FROM @ids i CROSS JOIN dbo.DiaryLogs l
WHERE l.LogId = @logId AND l.UserId <> @userId;
SELECT CommentId FROM @ids;";
            return await _db.ScalarAsync<int>(sql,
                DbHelper.P("@logId", SqlDbType.Int, logId),
                DbHelper.P("@userId", SqlDbType.Int, userId),
                DbHelper.P("@text", SqlDbType.NVarChar, text, 500));
        }

        /// <summary>
        /// Yorum siler. Yetki SQL'in içinde kontrol edilir: yorumu yazan, logun sahibi veya admin silebilir.
        /// Silinen satır 0 ise kullanıcının yetkisi yoktur.
        /// </summary>
        public Task<int> DeleteCommentAsync(int commentId, int userId, bool isAdmin)
        {
            const string sql = @"
DELETE c FROM dbo.LogComments c
INNER JOIN dbo.DiaryLogs l ON l.LogId = c.LogId
WHERE c.CommentId = @id AND (@isAdmin = 1 OR c.UserId = @userId OR l.UserId = @userId);
DECLARE @n INT = @@ROWCOUNT;
IF @n > 0 DELETE FROM dbo.Notifications WHERE Type = 3 AND CommentId = @id;
SELECT @n;";
            return _db.ScalarAsync<int>(sql,
                DbHelper.P("@id", SqlDbType.Int, commentId),
                DbHelper.P("@userId", SqlDbType.Int, userId),
                DbHelper.P("@isAdmin", SqlDbType.Bit, isAdmin));
        }

        /// <summary>Yorumun ait olduğu log (silme sonrası geri dönüş için).</summary>
        public Task<int> GetCommentLogIdAsync(int commentId)
        {
            return _db.ScalarAsync<int>("SELECT LogId FROM dbo.LogComments WHERE CommentId = @id;",
                DbHelper.P("@id", SqlDbType.Int, commentId));
        }
    }
}
