using System.Data;
using Cinechive.ViewModels;

namespace Cinechive.Data
{
    /// <summary>
    /// Birlikte izleme gecesi. Yetki kuralları SQL koşullarının içindedir:
    /// her işlem @userId'nin geceye üyeliğini (veya ev sahipliğini) ve gecenin durumunu aynı komutta denetler.
    /// Bildirimler ilgili işlemle aynı transaction içinde oluşturulur.
    /// </summary>
    public class PartyRepository
    {
        public const int MaxFilmsPerMember = 5;
        public const int MaxMembers = 20;

        private readonly DbHelper _db;

        public PartyRepository(DbHelper db)
        {
            _db = db;
        }

        // @ids: C#'ta int listesinden üretilir. Yalnızca ev sahibiyle takip ilişkisi olan aktif kullanıcılar davet edilir.
        private const string InviteSql = @"
DECLARE @new TABLE (UserId INT PRIMARY KEY);
INSERT INTO @new (UserId)
SELECT TOP (@max - (SELECT COUNT(*) FROM dbo.PartyMembers WITH (UPDLOCK, HOLDLOCK) WHERE PartyId = @partyId)) u.UserId
FROM dbo.Users u
WHERE u.IsActive = 1 AND u.UserId <> @userId
  AND u.UserId IN (SELECT TRY_CAST(value AS INT) FROM STRING_SPLIT(@ids, ','))
  AND EXISTS (SELECT 1 FROM dbo.UserFollows f
              WHERE (f.FollowerId = @userId AND f.FolloweeId = u.UserId)
                 OR (f.FollowerId = u.UserId AND f.FolloweeId = @userId))
  AND NOT EXISTS (SELECT 1 FROM dbo.PartyMembers m WHERE m.PartyId = @partyId AND m.UserId = u.UserId)
ORDER BY u.UserId;
INSERT INTO dbo.PartyMembers (PartyId, UserId, Status) SELECT @partyId, UserId, 0 FROM @new;
INSERT INTO dbo.Notifications (UserId, ActorId, Type, PartyId) SELECT UserId, @userId, 4, @partyId FROM @new;";

        private static string Csv(IEnumerable<int> ids) => string.Join(',', ids.Where(i => i > 0).Distinct().Take(50));

        public Task<int> CreateAsync(int userId, string title, string? note, DateTime eventDate, IEnumerable<int> invitees)
        {
            return _db.ScalarAsync<int>(@"
SET NOCOUNT ON; SET XACT_ABORT ON;
BEGIN TRANSACTION;
INSERT INTO dbo.WatchParties (HostId, Title, Note, EventDate) VALUES (@userId, @title, @note, @date);
DECLARE @partyId INT = CAST(SCOPE_IDENTITY() AS INT);
INSERT INTO dbo.PartyMembers (PartyId, UserId, Status) VALUES (@partyId, @userId, 1);
" + InviteSql + @"
COMMIT;
SELECT @partyId;",
                DbHelper.P("@userId", SqlDbType.Int, userId),
                DbHelper.P("@title", SqlDbType.NVarChar, title, 100),
                DbHelper.P("@note", SqlDbType.NVarChar, note, 300),
                DbHelper.P("@date", SqlDbType.DateTime2, eventDate),
                DbHelper.P("@ids", SqlDbType.VarChar, Csv(invitees), 1000),
                DbHelper.P("@max", SqlDbType.Int, MaxMembers));
        }

        /// <summary>Ev sahibi, oylama açıkken yeni kişi davet eder. Davet edilen kişi sayısını döndürür.</summary>
        public Task<int> InviteAsync(int partyId, int userId, IEnumerable<int> invitees)
        {
            return _db.ScalarAsync<int>(@"
SET NOCOUNT ON; SET XACT_ABORT ON;
IF NOT EXISTS (SELECT 1 FROM dbo.WatchParties WHERE PartyId = @partyId AND HostId = @userId AND Status = 0)
BEGIN SELECT 0; RETURN; END
BEGIN TRANSACTION;
" + InviteSql + @"
COMMIT;
SELECT COUNT(*) FROM @new;",
                DbHelper.P("@partyId", SqlDbType.Int, partyId),
                DbHelper.P("@userId", SqlDbType.Int, userId),
                DbHelper.P("@ids", SqlDbType.VarChar, Csv(invitees), 1000),
                DbHelper.P("@max", SqlDbType.Int, MaxMembers));
        }

        public Task<List<PartyCandidate>> GetCandidatesAsync(int userId, int? partyId = null)
        {
            return _db.QueryAsync(@"
SELECT TOP (100) u.UserId, u.Username, u.FullName
FROM dbo.Users u
WHERE u.IsActive = 1 AND u.UserId <> @userId
  AND EXISTS (SELECT 1 FROM dbo.UserFollows f
              WHERE (f.FollowerId = @userId AND f.FolloweeId = u.UserId)
                 OR (f.FollowerId = u.UserId AND f.FolloweeId = @userId))
  AND (@partyId IS NULL OR NOT EXISTS (SELECT 1 FROM dbo.PartyMembers m WHERE m.PartyId = @partyId AND m.UserId = u.UserId))
ORDER BY u.Username;",
                r => new PartyCandidate { UserId = r.GetInt("UserId"), Username = r.GetStr("Username"), FullName = r.GetStr("FullName") },
                DbHelper.P("@userId", SqlDbType.Int, userId),
                DbHelper.P("@partyId", SqlDbType.Int, partyId));
        }

        public Task<List<PartyListItem>> GetForUserAsync(int userId)
        {
            return _db.QueryAsync(@"
SELECT TOP (100) p.PartyId, p.Title, p.EventDate, p.Status, m.Status AS MyReply, p.HostId, h.Username AS HostUsername,
       (SELECT COUNT(*) FROM dbo.PartyMembers x INNER JOIN dbo.Users xu ON xu.UserId = x.UserId
         WHERE x.PartyId = p.PartyId AND x.Status = 1 AND xu.IsActive = 1) AS JoinedCount,
       (SELECT COUNT(*) FROM dbo.PartyFilms x WHERE x.PartyId = p.PartyId) AS FilmCount,
       w.Title AS WinnerTitle, w.ReleaseYear AS WinnerYear, w.PosterUrl AS WinnerPosterUrl
FROM dbo.PartyMembers m
INNER JOIN dbo.WatchParties p ON p.PartyId = m.PartyId
INNER JOIN dbo.Users h ON h.UserId = p.HostId
LEFT JOIN dbo.Films w ON w.FilmId = p.WinnerFilmId
WHERE m.UserId = @userId AND h.IsActive = 1
ORDER BY p.EventDate DESC;",
                r => new PartyListItem
                {
                    PartyId = r.GetInt("PartyId"),
                    Title = r.GetStr("Title"),
                    EventDate = r.GetDate("EventDate"),
                    Status = (PartyStatus)r.GetInt("Status"),
                    MyReply = (PartyReply)r.GetInt("MyReply"),
                    HostUsername = r.GetStr("HostUsername"),
                    IsHost = r.GetInt("HostId") == userId,
                    JoinedCount = r.GetInt("JoinedCount"),
                    FilmCount = r.GetInt("FilmCount"),
                    WinnerTitle = r.GetStrOrNull("WinnerTitle"),
                    WinnerYear = r.GetIntOrNull("WinnerYear"),
                    WinnerPosterUrl = r.GetStrOrNull("WinnerPosterUrl")
                },
                DbHelper.P("@userId", SqlDbType.Int, userId));
        }

        /// <summary>Gece bilgisi; kullanıcı davetli değilse null (sayfa 404 döner).</summary>
        public Task<PartyInfo?> GetAsync(int partyId, int userId)
        {
            return _db.QueryFirstOrDefaultAsync(@"
SELECT p.PartyId, p.HostId, h.Username AS HostUsername, p.Title, p.Note, p.EventDate, p.Status, p.WinnerFilmId, p.WasTie,
       m.Status AS MyReply
FROM dbo.WatchParties p
INNER JOIN dbo.PartyMembers m ON m.PartyId = p.PartyId AND m.UserId = @userId
INNER JOIN dbo.Users h ON h.UserId = p.HostId
WHERE p.PartyId = @partyId AND h.IsActive = 1;",
                r => new PartyInfo
                {
                    PartyId = r.GetInt("PartyId"),
                    HostId = r.GetInt("HostId"),
                    HostUsername = r.GetStr("HostUsername"),
                    Title = r.GetStr("Title"),
                    Note = r.GetStrOrNull("Note"),
                    EventDate = r.GetDate("EventDate"),
                    Status = (PartyStatus)r.GetInt("Status"),
                    WinnerFilmId = r.GetIntOrNull("WinnerFilmId"),
                    WasTie = r.GetBool("WasTie"),
                    MyReply = (PartyReply)r.GetInt("MyReply")
                },
                DbHelper.P("@partyId", SqlDbType.Int, partyId),
                DbHelper.P("@userId", SqlDbType.Int, userId));
        }

        public Task<List<PartyMember>> GetMembersAsync(int partyId)
        {
            return _db.QueryAsync(@"
SELECT u.UserId, u.Username, u.FullName, m.Status,
       (SELECT COUNT(*) FROM dbo.PartyVotes v WHERE v.PartyId = m.PartyId AND v.UserId = m.UserId) AS VoteCount
FROM dbo.PartyMembers m
INNER JOIN dbo.Users u ON u.UserId = m.UserId
WHERE m.PartyId = @partyId AND u.IsActive = 1
ORDER BY CASE m.Status WHEN 1 THEN 0 WHEN 0 THEN 1 ELSE 2 END, u.Username;",
                r => new PartyMember
                {
                    UserId = r.GetInt("UserId"),
                    Username = r.GetStr("Username"),
                    FullName = r.GetStr("FullName"),
                    Reply = (PartyReply)r.GetInt("Status"),
                    VoteCount = r.GetInt("VoteCount")
                },
                DbHelper.P("@partyId", SqlDbType.Int, partyId));
        }

        public Task<List<PartyFilm>> GetFilmsAsync(int partyId, int userId)
        {
            return _db.QueryAsync(@"
SELECT f.FilmId, f.Title, f.ReleaseYear, f.DurationMinutes, f.PosterUrl, pf.AddedBy, a.Username AS AddedByUsername,
       v.Votes, v.Mine, v.Voters,
       (SELECT STRING_AGG(u.Username, N', ') WITHIN GROUP (ORDER BY u.Username)
          FROM dbo.PartyMembers m INNER JOIN dbo.Users u ON u.UserId = m.UserId
         WHERE m.PartyId = pf.PartyId AND m.Status = 1 AND u.IsActive = 1
           AND EXISTS (SELECT 1 FROM dbo.DiaryLogs l WHERE l.UserId = u.UserId AND l.FilmId = f.FilmId)) AS SeenBy
FROM dbo.PartyFilms pf
INNER JOIN dbo.Films f ON f.FilmId = pf.FilmId
LEFT JOIN dbo.Users a ON a.UserId = pf.AddedBy
OUTER APPLY (SELECT COUNT(*) AS Votes,
                    ISNULL(MAX(CASE WHEN pv.UserId = @userId THEN 1 ELSE 0 END), 0) AS Mine,
                    STRING_AGG(vu.Username, N', ') WITHIN GROUP (ORDER BY vu.Username) AS Voters
               FROM dbo.PartyVotes pv INNER JOIN dbo.Users vu ON vu.UserId = pv.UserId
              WHERE pv.PartyId = pf.PartyId AND pv.FilmId = pf.FilmId AND vu.IsActive = 1) v
WHERE pf.PartyId = @partyId
ORDER BY v.Votes DESC, pf.AddedAt, f.Title;",
                r => new PartyFilm
                {
                    FilmId = r.GetInt("FilmId"),
                    Title = r.GetStr("Title"),
                    ReleaseYear = r.GetInt("ReleaseYear"),
                    DurationMinutes = r.GetInt("DurationMinutes"),
                    PosterUrl = r.GetStrOrNull("PosterUrl"),
                    AddedBy = r.GetIntOrNull("AddedBy"),
                    AddedByUsername = r.GetStrOrNull("AddedByUsername"),
                    Votes = r.GetInt("Votes"),
                    VotedByMe = r.GetInt("Mine") == 1,
                    Voters = r.GetStrOrNull("Voters"),
                    SeenBy = r.GetStrOrNull("SeenBy")
                },
                DbHelper.P("@partyId", SqlDbType.Int, partyId),
                DbHelper.P("@userId", SqlDbType.Int, userId));
        }

        /// <summary>Gelmeyeceğini söylemeyen hiç kimsenin izlemediği filmler; çok kişinin izlenecekler listesinde olan öne çıkar.</summary>
        public Task<List<MatchFilm>> GetSuggestionsAsync(int partyId, int count)
        {
            return _db.QueryAsync(@"
WITH M AS (SELECT UserId FROM dbo.PartyMembers WHERE PartyId = @partyId AND Status <> 2)
SELECT TOP (@count) f.FilmId, f.Title, f.ReleaseYear, f.PosterUrl, s.AvgRating
FROM dbo.Films f
OUTER APPLY (SELECT AVG(CAST(l.Rating AS DECIMAL(4,2))) AS AvgRating FROM dbo.DiaryLogs l WHERE l.FilmId = f.FilmId) s
WHERE NOT EXISTS (SELECT 1 FROM dbo.DiaryLogs l INNER JOIN M ON M.UserId = l.UserId WHERE l.FilmId = f.FilmId)
  AND NOT EXISTS (SELECT 1 FROM dbo.PartyFilms pf WHERE pf.PartyId = @partyId AND pf.FilmId = f.FilmId)
ORDER BY (SELECT COUNT(*) FROM dbo.Watchlist w INNER JOIN M ON M.UserId = w.UserId WHERE w.FilmId = f.FilmId) DESC,
         ISNULL(s.AvgRating, 0) DESC, f.Title;",
                r => new MatchFilm
                {
                    FilmId = r.GetInt("FilmId"),
                    Title = r.GetStr("Title"),
                    ReleaseYear = r.GetInt("ReleaseYear"),
                    PosterUrl = r.GetStrOrNull("PosterUrl"),
                    AvgRating = r.GetDecOrNull("AvgRating")
                },
                DbHelper.P("@partyId", SqlDbType.Int, partyId),
                DbHelper.P("@count", SqlDbType.Int, count));
        }

        /// <summary>Daveti yanıtlar. Vazgeçenin oyları silinir; katılan ev sahibine bildirilir. Ev sahibi kendi yanıtını değiştiremez.</summary>
        public async Task<bool> ReplyAsync(int partyId, int userId, bool join)
        {
            return await _db.ScalarAsync<int>(@"
SET NOCOUNT ON; SET XACT_ABORT ON;
BEGIN TRANSACTION;
DECLARE @host INT;
UPDATE m SET Status = @status, @host = p.HostId
FROM dbo.PartyMembers m INNER JOIN dbo.WatchParties p ON p.PartyId = m.PartyId
WHERE m.PartyId = @partyId AND m.UserId = @userId AND p.HostId <> @userId AND p.Status <> 2 AND m.Status <> @status;
DECLARE @n INT = @@ROWCOUNT;
IF @n = 1 AND @status = 2
    DELETE v FROM dbo.PartyVotes v INNER JOIN dbo.WatchParties p ON p.PartyId = v.PartyId
    WHERE v.PartyId = @partyId AND v.UserId = @userId AND p.Status = 0;
IF @n = 1
    DELETE FROM dbo.Notifications WHERE PartyId = @partyId AND ActorId = @userId AND Type = 7 AND IsRead = 0;
IF @n = 1 AND @status = 1
    INSERT INTO dbo.Notifications (UserId, ActorId, Type, PartyId) VALUES (@host, @userId, 7, @partyId);
COMMIT;
SELECT @n;",
                DbHelper.P("@partyId", SqlDbType.Int, partyId),
                DbHelper.P("@userId", SqlDbType.Int, userId),
                DbHelper.P("@status", SqlDbType.TinyInt, join ? 1 : 2)) == 1;
        }

        /// <summary>Film önerir; öneren kişinin oyu otomatik verilir.</summary>
        public async Task<PartyAddResult> AddFilmAsync(int partyId, int userId, int filmId)
        {
            return (PartyAddResult)await _db.ScalarAsync<int>(@"
SET NOCOUNT ON; SET XACT_ABORT ON;
BEGIN TRANSACTION;
DECLARE @r INT = 0, @mine INT;
SELECT @mine = COUNT(*) FROM dbo.PartyFilms WITH (UPDLOCK, HOLDLOCK) WHERE PartyId = @partyId AND AddedBy = @userId;
IF NOT EXISTS (SELECT 1 FROM dbo.WatchParties p INNER JOIN dbo.PartyMembers m ON m.PartyId = p.PartyId
               WHERE p.PartyId = @partyId AND p.Status = 0 AND m.UserId = @userId AND m.Status = 1) SET @r = 1;
ELSE IF NOT EXISTS (SELECT 1 FROM dbo.Films WHERE FilmId = @filmId) SET @r = 4;
ELSE IF EXISTS (SELECT 1 FROM dbo.PartyFilms WHERE PartyId = @partyId AND FilmId = @filmId) SET @r = 2;
ELSE IF @mine >= @max SET @r = 3;
IF @r = 0
BEGIN
    INSERT INTO dbo.PartyFilms (PartyId, FilmId, AddedBy) VALUES (@partyId, @filmId, @userId);
    INSERT INTO dbo.PartyVotes (PartyId, FilmId, UserId) VALUES (@partyId, @filmId, @userId);
END
COMMIT;
SELECT @r;",
                DbHelper.P("@partyId", SqlDbType.Int, partyId),
                DbHelper.P("@userId", SqlDbType.Int, userId),
                DbHelper.P("@filmId", SqlDbType.Int, filmId),
                DbHelper.P("@max", SqlDbType.Int, MaxFilmsPerMember));
        }

        /// <summary>Öneriyi yalnızca öneren kişi veya ev sahibi, oylama açıkken kaldırabilir.</summary>
        public async Task<bool> RemoveFilmAsync(int partyId, int userId, int filmId)
        {
            return await _db.ScalarAsync<int>(@"
SET NOCOUNT ON;
DELETE pf FROM dbo.PartyFilms pf
INNER JOIN dbo.WatchParties p ON p.PartyId = pf.PartyId
INNER JOIN dbo.PartyMembers m ON m.PartyId = p.PartyId AND m.UserId = @userId AND m.Status = 1
WHERE pf.PartyId = @partyId AND pf.FilmId = @filmId AND p.Status = 0 AND (pf.AddedBy = @userId OR p.HostId = @userId);
SELECT @@ROWCOUNT;",
                DbHelper.P("@partyId", SqlDbType.Int, partyId),
                DbHelper.P("@userId", SqlDbType.Int, userId),
                DbHelper.P("@filmId", SqlDbType.Int, filmId)) > 0;
        }

        /// <summary>Oy verir veya geri alır. Aynı istek iki kez gelirse sonuç değişmez. Yetki yoksa false.</summary>
        public async Task<bool> VoteAsync(int partyId, int userId, int filmId, bool vote)
        {
            return await _db.ScalarAsync<int>(@"
SET NOCOUNT ON; SET XACT_ABORT ON;
BEGIN TRANSACTION;
DECLARE @ok INT = 0;
SELECT @ok = 1 FROM dbo.WatchParties p WITH (HOLDLOCK)
INNER JOIN dbo.PartyMembers m ON m.PartyId = p.PartyId AND m.UserId = @userId AND m.Status = 1
INNER JOIN dbo.PartyFilms pf ON pf.PartyId = p.PartyId AND pf.FilmId = @filmId
WHERE p.PartyId = @partyId AND p.Status = 0;
IF @ok = 1 AND @vote = 1
    INSERT INTO dbo.PartyVotes (PartyId, FilmId, UserId)
    SELECT @partyId, @filmId, @userId
    WHERE NOT EXISTS (SELECT 1 FROM dbo.PartyVotes WITH (UPDLOCK, HOLDLOCK)
                      WHERE PartyId = @partyId AND FilmId = @filmId AND UserId = @userId);
IF @ok = 1 AND @vote = 0
    DELETE FROM dbo.PartyVotes WHERE PartyId = @partyId AND FilmId = @filmId AND UserId = @userId;
COMMIT;
SELECT @ok;",
                DbHelper.P("@partyId", SqlDbType.Int, partyId),
                DbHelper.P("@userId", SqlDbType.Int, userId),
                DbHelper.P("@filmId", SqlDbType.Int, filmId),
                DbHelper.P("@vote", SqlDbType.Bit, vote)) == 1;
        }

        /// <summary>
        /// Oylamayı kapatır: en çok oyu alan film kazanır, beraberlikte kura (NEWID) çekilir.
        /// Gelmeyeceğini söylemeyen herkese bildirim gider. Hiç oy yoksa veya yetki yoksa false.
        /// </summary>
        public async Task<bool> DecideAsync(int partyId, int userId)
        {
            return await _db.ScalarAsync<int>(@"
SET NOCOUNT ON; SET XACT_ABORT ON;
BEGIN TRANSACTION;
DECLARE @n INT = 0, @top INT, @ties INT, @winner INT;
IF EXISTS (SELECT 1 FROM dbo.WatchParties WITH (UPDLOCK, HOLDLOCK) WHERE PartyId = @partyId AND HostId = @userId AND Status = 0)
BEGIN
    DECLARE @t TABLE (FilmId INT PRIMARY KEY, Votes INT);
    INSERT INTO @t (FilmId, Votes)
    SELECT v.FilmId, COUNT(*) FROM dbo.PartyVotes v INNER JOIN dbo.Users u ON u.UserId = v.UserId
    WHERE v.PartyId = @partyId AND u.IsActive = 1 GROUP BY v.FilmId;
    SELECT @top = MAX(Votes) FROM @t;
    SELECT @ties = COUNT(*) FROM @t WHERE Votes = @top;
    SELECT TOP (1) @winner = FilmId FROM @t WHERE Votes = @top ORDER BY NEWID();
    IF @winner IS NOT NULL
    BEGIN
        UPDATE dbo.WatchParties SET Status = 1, WinnerFilmId = @winner, WasTie = CASE WHEN @ties > 1 THEN 1 ELSE 0 END
        WHERE PartyId = @partyId;
        SET @n = 1;
        INSERT INTO dbo.Notifications (UserId, ActorId, Type, PartyId)
        SELECT UserId, @userId, 5, @partyId FROM dbo.PartyMembers WHERE PartyId = @partyId AND UserId <> @userId AND Status <> 2;
    END
END
COMMIT;
SELECT @n;",
                DbHelper.P("@partyId", SqlDbType.Int, partyId),
                DbHelper.P("@userId", SqlDbType.Int, userId)) == 1;
        }

        /// <summary>Geceyi iptal eder ve davetlilere haber verir.</summary>
        public async Task<bool> CancelAsync(int partyId, int userId)
        {
            return await _db.ScalarAsync<int>(@"
SET NOCOUNT ON; SET XACT_ABORT ON;
BEGIN TRANSACTION;
UPDATE dbo.WatchParties SET Status = 2 WHERE PartyId = @partyId AND HostId = @userId AND Status <> 2;
DECLARE @n INT = @@ROWCOUNT;
IF @n = 1
BEGIN
    DELETE FROM dbo.Notifications WHERE PartyId = @partyId AND Type IN (4, 5) AND IsRead = 0;
    INSERT INTO dbo.Notifications (UserId, ActorId, Type, PartyId)
    SELECT UserId, @userId, 6, @partyId FROM dbo.PartyMembers WHERE PartyId = @partyId AND UserId <> @userId AND Status <> 2;
END
COMMIT;
SELECT @n;",
                DbHelper.P("@partyId", SqlDbType.Int, partyId),
                DbHelper.P("@userId", SqlDbType.Int, userId)) == 1;
        }

        /// <summary>İptal edilmiş geceyi kalıcı olarak siler (yalnızca ev sahibi).</summary>
        public async Task<bool> DeleteAsync(int partyId, int userId)
        {
            return await _db.ScalarAsync<int>(@"
SET NOCOUNT ON;
DELETE FROM dbo.WatchParties WHERE PartyId = @partyId AND HostId = @userId AND Status = 2;
SELECT @@ROWCOUNT;",
                DbHelper.P("@partyId", SqlDbType.Int, partyId),
                DbHelper.P("@userId", SqlDbType.Int, userId)) == 1;
        }
    }
}
