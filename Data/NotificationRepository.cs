using System.Data;
using Cinechive.ViewModels;

namespace Cinechive.Data
{
    /// <summary>
    /// Bildirimler: okunmamış sayısı (zil), sayfalı liste, okundu işaretleme.
    /// Bildirimler takip/beğeni/yorum işlemleriyle aynı SQL komutunda SocialRepository tarafından oluşturulur.
    /// Pasif hesapların yaptığı işlemler listede ve sayaçta gösterilmez.
    /// </summary>
    public class NotificationRepository
    {
        private readonly DbHelper _db;

        public NotificationRepository(DbHelper db)
        {
            _db = db;
        }

        public Task<int> GetUnreadCountAsync(int userId)
        {
            return _db.ScalarAsync<int>(@"
SELECT COUNT(*) FROM dbo.Notifications n
INNER JOIN dbo.Users a ON a.UserId = n.ActorId
WHERE n.UserId = @userId AND n.IsRead = 0 AND a.IsActive = 1;",
                DbHelper.P("@userId", SqlDbType.Int, userId));
        }

        public async Task<PagedResult<NotificationItem>> GetPageAsync(int userId, int page, int pageSize)
        {
            page = PagedResult<NotificationItem>.NormalizePage(page);
            const string from = @"
FROM dbo.Notifications n
INNER JOIN dbo.Users a ON a.UserId = n.ActorId
LEFT JOIN dbo.DiaryLogs l ON l.LogId = n.LogId
LEFT JOIN dbo.Films f ON f.FilmId = l.FilmId
LEFT JOIN dbo.LogComments c ON c.CommentId = n.CommentId
LEFT JOIN dbo.WatchParties p ON p.PartyId = n.PartyId
LEFT JOIN dbo.Films pw ON pw.FilmId = p.WinnerFilmId
LEFT JOIN dbo.FilmMessages fm ON fm.MessageId = n.MessageId
LEFT JOIN dbo.Films cf ON cf.FilmId = fm.FilmId
WHERE n.UserId = @userId AND a.IsActive = 1";
            string countSql = "SELECT COUNT(*) " + from + ";";
            string pageSql = @"
SELECT n.NotificationId, n.Type, n.LogId, n.IsRead, n.CreatedAt,
       a.Username AS ActorUsername, a.FullName AS ActorFullName, a.AvatarUrl AS ActorAvatarUrl,
       COALESCE(f.Title, pw.Title, cf.Title) AS FilmTitle, n.MessageId, fm.FilmId AS ChatFilmId, c.CommentText, n.PartyId, p.Title AS PartyTitle,
       CASE WHEN n.Type = 1 AND EXISTS (SELECT 1 FROM dbo.UserFollows uf
                                        WHERE uf.FollowerId = @userId AND uf.FolloweeId = n.ActorId)
            THEN 1 ELSE 0 END AS FollowsBack
" + from + @"
ORDER BY n.CreatedAt DESC, n.NotificationId DESC
OFFSET @offset ROWS FETCH NEXT @pageSize ROWS ONLY;";
            var (total, items) = await _db.QueryPagedAsync(countSql, pageSql, r => new NotificationItem
            {
                NotificationId = r.GetInt("NotificationId"),
                Type = r.GetInt("Type"),
                LogId = r.GetIntOrNull("LogId"),
                IsRead = r.GetBool("IsRead"),
                CreatedAt = r.GetDate("CreatedAt"),
                ActorUsername = r.GetStr("ActorUsername"),
                ActorFullName = r.GetStr("ActorFullName"),
                ActorAvatarUrl = r.GetStrOrNull("ActorAvatarUrl"),
                FilmTitle = r.GetStrOrNull("FilmTitle"),
                CommentText = r.GetStrOrNull("CommentText"),
                PartyId = r.GetIntOrNull("PartyId"),
                MessageId = r.GetIntOrNull("MessageId"),
                ChatFilmId = r.GetIntOrNull("ChatFilmId"),
                PartyTitle = r.GetStrOrNull("PartyTitle"),
                FollowsBack = r.GetInt("FollowsBack") == 1
            },
            DbHelper.P("@userId", SqlDbType.Int, userId),
            DbHelper.P("@offset", SqlDbType.Int, (page - 1) * pageSize),
            DbHelper.P("@pageSize", SqlDbType.Int, pageSize));
            return new PagedResult<NotificationItem>(items, total, page, pageSize);
        }

        /// <summary>Kullanıcının tüm okunmamış bildirimlerini okundu yapar.</summary>
        public Task<int> MarkAllReadAsync(int userId)
        {
            return _db.ExecuteAsync("UPDATE dbo.Notifications SET IsRead = 1 WHERE UserId = @userId AND IsRead = 0;",
                DbHelper.P("@userId", SqlDbType.Int, userId));
        }

        /// <summary>Okunmuş bildirimleri siler (yalnızca kendi bildirimleri).</summary>
        public Task<int> DeleteReadAsync(int userId)
        {
            return _db.ExecuteAsync("DELETE FROM dbo.Notifications WHERE UserId = @userId AND IsRead = 1;",
                DbHelper.P("@userId", SqlDbType.Int, userId));
        }
    }
}
