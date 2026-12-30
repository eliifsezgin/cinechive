using System.Data;
using Cinechive.ViewModels;

namespace Cinechive.Data
{
    /// <summary>
    /// Spoiler korumalı film sohbeti. Erişim kuralı (filmi loglamış olmak) SQL koşullarının içindedir:
    /// loglamamış kullanıcı için mesaj sorgusu satır döndürmez, yazma isteği satır eklemez.
    /// </summary>
    public class ChatRepository
    {
        public const int MaxLength = 1000;
        private const int MaxPerMinute = 10;

        private readonly DbHelper _db;

        public ChatRepository(DbHelper db)
        {
            _db = db;
        }

        private const string RoomSelect = @"
SELECT f.FilmId, f.Title, f.ReleaseYear, f.PosterUrl, s.MessageCount, s.PeopleCount, s.LastAt,
       CASE WHEN EXISTS (SELECT 1 FROM dbo.DiaryLogs l WHERE l.FilmId = f.FilmId AND l.UserId = @userId) THEN 1 ELSE 0 END AS HasWatched
FROM dbo.Films f
CROSS APPLY (SELECT COUNT(*) AS MessageCount, COUNT(DISTINCT m.UserId) AS PeopleCount, MAX(m.CreatedAt) AS LastAt
             FROM dbo.FilmMessages m INNER JOIN dbo.Users u ON u.UserId = m.UserId
             WHERE m.FilmId = f.FilmId AND u.IsActive = 1) s";

        private static ChatRoom MapRoom(Microsoft.Data.SqlClient.SqlDataReader r) => new()
        {
            FilmId = r.GetInt("FilmId"),
            Title = r.GetStr("Title"),
            ReleaseYear = r.GetInt("ReleaseYear"),
            PosterUrl = r.GetStrOrNull("PosterUrl"),
            MessageCount = r.GetInt("MessageCount"),
            PeopleCount = r.GetInt("PeopleCount"),
            LastAt = r.GetDateOrNull("LastAt"),
            HasWatched = r.GetInt("HasWatched") == 1
        };

        /// <summary>Oda bilgisi (sayılar). Misafir için userId 0 verilir.</summary>
        public Task<ChatRoom?> GetRoomAsync(int filmId, int userId)
        {
            return _db.QueryFirstOrDefaultAsync(RoomSelect + " WHERE f.FilmId = @filmId;", MapRoom,
                DbHelper.P("@filmId", SqlDbType.Int, filmId),
                DbHelper.P("@userId", SqlDbType.Int, userId));
        }

        /// <summary>Kullanıcının girebildiği odalar: loglanan filmler, son konuşulan üstte.</summary>
        public Task<List<ChatRoom>> GetMyRoomsAsync(int userId)
        {
            return _db.QueryAsync("SELECT TOP (60) x.* FROM (" + RoomSelect + @") x
WHERE x.HasWatched = 1
ORDER BY CASE WHEN x.LastAt IS NULL THEN 1 ELSE 0 END, x.LastAt DESC, x.Title;", MapRoom,
                DbHelper.P("@userId", SqlDbType.Int, userId));
        }

        /// <summary>
        /// Mesajları eskiden yeniye döndürür. after: bundan yeniler, before: bundan eskiler (ikisi de null ise en yeniler).
        /// Kullanıcı filmi loglamadıysa ve moderating değilse boş döner.
        /// </summary>
        public async Task<List<ChatMessage>> GetMessagesAsync(int filmId, int userId, bool isAdmin, bool moderating, int? after, int? before, int count)
        {
            // after varken en eskilerden başlanır ki araya mesaj kaçmasın
            var list = await _db.QueryAsync(@"
SELECT TOP (@count) m.MessageId, m.UserId, u.Username, u.FullName, m.MessageText, m.CreatedAt, m.ReplyToId,
       ru.Username AS ReplyUsername, LEFT(rm.MessageText, 120) AS ReplyText, lr.Rating AS AuthorRating
FROM dbo.FilmMessages m
INNER JOIN dbo.Users u ON u.UserId = m.UserId
LEFT JOIN (dbo.FilmMessages rm INNER JOIN dbo.Users ru ON ru.UserId = rm.UserId AND ru.IsActive = 1) ON rm.MessageId = m.ReplyToId
OUTER APPLY (SELECT TOP (1) l.Rating FROM dbo.DiaryLogs l WHERE l.UserId = m.UserId AND l.FilmId = m.FilmId
             ORDER BY l.WatchedDate DESC, l.LogId DESC) lr
WHERE m.FilmId = @filmId AND u.IsActive = 1
  AND (@mod = 1 OR EXISTS (SELECT 1 FROM dbo.DiaryLogs d WHERE d.FilmId = @filmId AND d.UserId = @userId))
  AND (@after IS NULL OR m.MessageId > @after)
  AND (@before IS NULL OR m.MessageId < @before)
ORDER BY CASE WHEN @after IS NULL THEN -m.MessageId ELSE m.MessageId END;",
                r => new ChatMessage
                {
                    MessageId = r.GetInt("MessageId"),
                    UserId = r.GetInt("UserId"),
                    Username = r.GetStr("Username"),
                    FullName = r.GetStr("FullName"),
                    Text = r.GetStr("MessageText"),
                    CreatedAt = r.GetDate("CreatedAt"),
                    AuthorRating = r.GetDecOrNull("AuthorRating"),
                    ReplyToId = r.GetIntOrNull("ReplyToId"),
                    ReplyUsername = r.GetStrOrNull("ReplyUsername"),
                    ReplyText = r.GetStrOrNull("ReplyText"),
                    IsMine = r.GetInt("UserId") == userId,
                    CanDelete = isAdmin || r.GetInt("UserId") == userId,
                    CanReply = !moderating
                },
                DbHelper.P("@filmId", SqlDbType.Int, filmId),
                DbHelper.P("@userId", SqlDbType.Int, userId),
                DbHelper.P("@mod", SqlDbType.Bit, isAdmin && moderating),
                DbHelper.P("@after", SqlDbType.Int, after),
                DbHelper.P("@before", SqlDbType.Int, before),
                DbHelper.P("@count", SqlDbType.Int, count));
            list.Sort((a, b) => a.MessageId.CompareTo(b.MessageId));
            return list;
        }

        /// <summary>
        /// Mesaj ekler. Yanıt başka filmin mesajına verilemez. Yanıtlanan kişiye, filmi hâlâ loglu ve aktifse bildirim gider.
        /// Çift gönderim ve dakikada 10'dan fazla mesaj engellenir.
        /// </summary>
        public async Task<ChatSendResult> SendAsync(int filmId, int userId, string text, int? replyToId)
        {
            return (ChatSendResult)await _db.ScalarAsync<int>(@"
SET NOCOUNT ON; SET XACT_ABORT ON;
BEGIN TRANSACTION;
DECLARE @r INT = 0, @recent INT, @id INT;
SELECT @recent = COUNT(*) FROM dbo.FilmMessages WITH (UPDLOCK, HOLDLOCK)
WHERE UserId = @userId AND CreatedAt > DATEADD(MINUTE, -1, SYSDATETIME());
IF NOT EXISTS (SELECT 1 FROM dbo.DiaryLogs WHERE FilmId = @filmId AND UserId = @userId) SET @r = 1;
ELSE IF EXISTS (SELECT 1 FROM dbo.FilmMessages WHERE FilmId = @filmId AND UserId = @userId AND MessageText = @text
                AND CreatedAt > DATEADD(MINUTE, -1, SYSDATETIME())) SET @r = 2;
ELSE IF @recent >= @max SET @r = 3;
IF @r = 0
BEGIN
    IF NOT EXISTS (SELECT 1 FROM dbo.FilmMessages WHERE MessageId = @reply AND FilmId = @filmId) SET @reply = NULL;
    INSERT INTO dbo.FilmMessages (FilmId, UserId, ReplyToId, MessageText) VALUES (@filmId, @userId, @reply, @text);
    SET @id = CAST(SCOPE_IDENTITY() AS INT);
    INSERT INTO dbo.Notifications (UserId, ActorId, Type, MessageId)
    SELECT m.UserId, @userId, 8, @id
    FROM dbo.FilmMessages m INNER JOIN dbo.Users u ON u.UserId = m.UserId
    WHERE m.MessageId = @reply AND m.UserId <> @userId AND u.IsActive = 1
      AND EXISTS (SELECT 1 FROM dbo.DiaryLogs l WHERE l.FilmId = @filmId AND l.UserId = m.UserId);
END
COMMIT;
SELECT @r;",
                DbHelper.P("@filmId", SqlDbType.Int, filmId),
                DbHelper.P("@userId", SqlDbType.Int, userId),
                DbHelper.P("@text", SqlDbType.NVarChar, text, MaxLength),
                DbHelper.P("@reply", SqlDbType.Int, replyToId),
                DbHelper.P("@max", SqlDbType.Int, MaxPerMinute));
        }

        /// <summary>Mesajı yalnızca yazan veya yönetici siler. Silinen mesajın film Id'sini, yetki yoksa 0 döndürür.</summary>
        public Task<int> DeleteAsync(int messageId, int userId, bool isAdmin)
        {
            return _db.ScalarAsync<int>(@"
SET NOCOUNT ON; SET XACT_ABORT ON;
BEGIN TRANSACTION;
DECLARE @d TABLE (FilmId INT);
DELETE FROM dbo.FilmMessages OUTPUT DELETED.FilmId INTO @d
WHERE MessageId = @id AND (UserId = @userId OR @isAdmin = 1);
IF EXISTS (SELECT 1 FROM @d) DELETE FROM dbo.Notifications WHERE Type = 8 AND MessageId = @id;
COMMIT;
SELECT ISNULL((SELECT FilmId FROM @d), 0);",
                DbHelper.P("@id", SqlDbType.Int, messageId),
                DbHelper.P("@userId", SqlDbType.Int, userId),
                DbHelper.P("@isAdmin", SqlDbType.Bit, isAdmin));
        }
    }
}
