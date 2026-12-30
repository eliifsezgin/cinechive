using System.Data;
using Cinechive.ViewModels;

namespace Cinechive.Data
{
    /// <summary>
    /// İki kullanıcının film zevkini karşılaştırır: ortak izlenenler, tür dağılımı,
    /// ortak izlenecekler ve ikisinin de izlemediği filmlerden "birlikte izleyin" önerileri.
    /// </summary>
    public class MatchRepository
    {
        private readonly DbHelper _db;

        public MatchRepository(DbHelper db)
        {
            _db = db;
        }

        /// <summary>İkisinin de logladığı filmler; her kullanıcı için o filme verdiği puanların ortalaması.</summary>
        public Task<List<CommonFilm>> GetCommonFilmsAsync(int me, int other)
        {
            const string sql = @"
SELECT f.FilmId, f.Title, f.ReleaseYear, f.PosterUrl,
       a.R AS MyRating, b.R AS TheirRating
FROM (SELECT FilmId, AVG(CAST(Rating AS DECIMAL(4,2))) AS R FROM dbo.DiaryLogs WHERE UserId = @me GROUP BY FilmId) a
INNER JOIN (SELECT FilmId, AVG(CAST(Rating AS DECIMAL(4,2))) AS R FROM dbo.DiaryLogs WHERE UserId = @other GROUP BY FilmId) b
        ON b.FilmId = a.FilmId
INNER JOIN dbo.Films f ON f.FilmId = a.FilmId
ORDER BY ABS(a.R - b.R), f.Title;";
            return _db.QueryAsync(sql, r => new CommonFilm
            {
                FilmId = r.GetInt("FilmId"),
                Title = r.GetStr("Title"),
                ReleaseYear = r.GetInt("ReleaseYear"),
                PosterUrl = r.GetStrOrNull("PosterUrl"),
                MyRating = r.GetDec("MyRating"),
                TheirRating = r.GetDec("TheirRating")
            },
            DbHelper.P("@me", SqlDbType.Int, me),
            DbHelper.P("@other", SqlDbType.Int, other));
        }

        /// <summary>Kullanıcının tür dağılımı: tür adı → log sayısı.</summary>
        public async Task<Dictionary<string, int>> GetGenreCountsAsync(int userId)
        {
            var rows = await _db.QueryAsync(@"
SELECT g.GenreName, COUNT(*) AS Cnt
FROM dbo.DiaryLogs l
INNER JOIN dbo.FilmGenres fg ON fg.FilmId = l.FilmId
INNER JOIN dbo.Genres g ON g.GenreId = fg.GenreId
WHERE l.UserId = @userId
GROUP BY g.GenreName;",
                r => (Name: r.GetStr("GenreName"), Cnt: r.GetInt("Cnt")),
                DbHelper.P("@userId", SqlDbType.Int, userId));
            return rows.ToDictionary(x => x.Name, x => x.Cnt);
        }

        /// <summary>İkisinin de izleneceklerinde olan filmler.</summary>
        public Task<List<MatchFilm>> GetSharedWatchlistAsync(int me, int other)
        {
            const string sql = @"
SELECT f.FilmId, f.Title, f.ReleaseYear, f.DurationMinutes, f.PosterUrl,
       (SELECT STRING_AGG(g.GenreName, ', ') FROM dbo.FilmGenres fg INNER JOIN dbo.Genres g ON g.GenreId = fg.GenreId WHERE fg.FilmId = f.FilmId) AS GenreNames,
       (SELECT AVG(CAST(l.Rating AS DECIMAL(4,2))) FROM dbo.DiaryLogs l WHERE l.FilmId = f.FilmId) AS AvgRating,
       1 AS InMine, 1 AS InTheirs
FROM dbo.Films f
WHERE EXISTS (SELECT 1 FROM dbo.Watchlist w WHERE w.UserId = @me AND w.FilmId = f.FilmId)
  AND EXISTS (SELECT 1 FROM dbo.Watchlist w WHERE w.UserId = @other AND w.FilmId = f.FilmId)
ORDER BY f.Title;";
            return _db.QueryAsync(sql, MapFilm,
                DbHelper.P("@me", SqlDbType.Int, me),
                DbHelper.P("@other", SqlDbType.Int, other));
        }

        /// <summary>
        /// Birlikte izleme önerileri: ikisinin de HİÇ loglamadığı filmler. Puan:
        /// site ortalaması (yoksa 3) + her birinin en çok izlediği 3 türle eşleşen her tür için 0.3
        /// + kimin izleneceklerindeyse 0.7. Ortak izlenecekler ayrıca gösterildiği için burada elenir.
        /// </summary>
        public Task<List<MatchFilm>> GetJointSuggestionsAsync(int me, int other, int count)
        {
            const string sql = @"
WITH FavMe AS (
    SELECT TOP (3) fg.GenreId FROM dbo.DiaryLogs l INNER JOIN dbo.FilmGenres fg ON fg.FilmId = l.FilmId
    WHERE l.UserId = @me GROUP BY fg.GenreId ORDER BY COUNT(*) DESC, AVG(l.Rating) DESC
),
FavOther AS (
    SELECT TOP (3) fg.GenreId FROM dbo.DiaryLogs l INNER JOIN dbo.FilmGenres fg ON fg.FilmId = l.FilmId
    WHERE l.UserId = @other GROUP BY fg.GenreId ORDER BY COUNT(*) DESC, AVG(l.Rating) DESC
),
Cand AS (
    SELECT f.FilmId, f.Title, f.ReleaseYear, f.DurationMinutes, f.PosterUrl,
           (SELECT STRING_AGG(g.GenreName, ', ') FROM dbo.FilmGenres fg INNER JOIN dbo.Genres g ON g.GenreId = fg.GenreId WHERE fg.FilmId = f.FilmId) AS GenreNames,
           (SELECT AVG(CAST(l.Rating AS DECIMAL(4,2))) FROM dbo.DiaryLogs l WHERE l.FilmId = f.FilmId) AS AvgRating,
           CASE WHEN EXISTS (SELECT 1 FROM dbo.Watchlist w WHERE w.UserId = @me AND w.FilmId = f.FilmId) THEN 1 ELSE 0 END AS InMine,
           CASE WHEN EXISTS (SELECT 1 FROM dbo.Watchlist w WHERE w.UserId = @other AND w.FilmId = f.FilmId) THEN 1 ELSE 0 END AS InTheirs,
           (SELECT COUNT(*) FROM dbo.FilmGenres fg WHERE fg.FilmId = f.FilmId AND fg.GenreId IN (SELECT GenreId FROM FavMe)) AS HitsMe,
           (SELECT COUNT(*) FROM dbo.FilmGenres fg WHERE fg.FilmId = f.FilmId AND fg.GenreId IN (SELECT GenreId FROM FavOther)) AS HitsOther
    FROM dbo.Films f
    WHERE NOT EXISTS (SELECT 1 FROM dbo.DiaryLogs l WHERE l.FilmId = f.FilmId AND l.UserId IN (@me, @other))
)
SELECT TOP (@count) *
FROM Cand
WHERE NOT (InMine = 1 AND InTheirs = 1)
ORDER BY ISNULL(AvgRating, 3.0) + HitsMe * 0.3 + HitsOther * 0.3 + InMine * 0.7 + InTheirs * 0.7 DESC, Title;";
            return _db.QueryAsync(sql, MapFilm,
                DbHelper.P("@me", SqlDbType.Int, me),
                DbHelper.P("@other", SqlDbType.Int, other),
                DbHelper.P("@count", SqlDbType.Int, count));
        }

        /// <summary>Takip edilen aktif kullanıcılar (uyum listesi için; en fazla 30).</summary>
        public Task<List<(int UserId, string Username, string FullName)>> GetFolloweesAsync(int userId)
        {
            return _db.QueryAsync(@"
SELECT TOP (30) u.UserId, u.Username, u.FullName
FROM dbo.UserFollows f
INNER JOIN dbo.Users u ON u.UserId = f.FolloweeId
WHERE f.FollowerId = @userId AND u.IsActive = 1
ORDER BY u.Username;",
                r => (r.GetInt("UserId"), r.GetStr("Username"), r.GetStr("FullName")),
                DbHelper.P("@userId", SqlDbType.Int, userId));
        }

        private static MatchFilm MapFilm(Microsoft.Data.SqlClient.SqlDataReader r) => new()
        {
            FilmId = r.GetInt("FilmId"),
            Title = r.GetStr("Title"),
            ReleaseYear = r.GetInt("ReleaseYear"),
            DurationMinutes = r.GetInt("DurationMinutes"),
            PosterUrl = r.GetStrOrNull("PosterUrl"),
            GenreNames = r.GetStrOrNull("GenreNames"),
            AvgRating = r.GetDecOrNull("AvgRating"),
            InMyWatchlist = r.GetInt("InMine") == 1,
            InTheirWatchlist = r.GetInt("InTheirs") == 1
        };

        /// <summary>
        /// Uyum yüzdesi:
        ///  - Puan uyumu: ortak filmlerde ortalama puan farkı d → 100 × (1 − d / 2.5), 0'ın altına inmez.
        ///  - Tür benzerliği: iki kullanıcının tür log sayısı vektörlerinin kosinüs benzerliği × 100.
        ///  - Birleşim: puan uyumunun ağırlığı ortak film sayısıyla artar (5 ve üzeri filmde %60).
        /// </summary>
        public static Compatibility Calculate(List<CommonFilm> common, Dictionary<string, int> mine, Dictionary<string, int> theirs)
        {
            var result = new Compatibility { CommonRatedCount = common.Count };
            if (common.Count > 0)
            {
                double avgDiff = common.Average(c => (double)c.Diff);
                result.RatingAgreement = (int)Math.Round(Math.Max(0, 100 * (1 - avgDiff / 2.5)));
            }
            if (mine.Count > 0 && theirs.Count > 0)
            {
                double dot = mine.Sum(kv => kv.Value * (double)(theirs.TryGetValue(kv.Key, out int t) ? t : 0));
                double na = Math.Sqrt(mine.Values.Sum(v => (double)v * v));
                double nb = Math.Sqrt(theirs.Values.Sum(v => (double)v * v));
                result.GenreSimilarity = (int)Math.Round(100 * dot / (na * nb));
            }
            if (result.RatingAgreement.HasValue && result.GenreSimilarity.HasValue)
            {
                double w = Math.Min(common.Count, 5) / 5.0 * 0.6;
                result.Percent = (int)Math.Round(w * result.RatingAgreement.Value + (1 - w) * result.GenreSimilarity.Value);
            }
            else
            {
                result.Percent = result.GenreSimilarity ?? result.RatingAgreement;
            }
            return result;
        }
    }
}
