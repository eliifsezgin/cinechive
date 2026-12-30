using System.Data;
using Cinechive.ViewModels;
using Microsoft.Data.SqlClient;

namespace Cinechive.Data
{
    /// <summary>
    /// Yıllık özet, aylık grafik, tür/yönetmen sıralaması, hedefler ve rozetler.
    /// Yıl filtresi, indeksi kullanabilmek için [1 Ocak, ertesi 1 Ocak) tarih aralığı parametreleriyle uygulanır.
    /// </summary>
    public class InsightRepository
    {
        private readonly DbHelper _db;

        public InsightRepository(DbHelper db)
        {
            _db = db;
        }

        private static SqlParameter[] YearParams(int userId, int year) => new[]
        {
            DbHelper.P("@userId", SqlDbType.Int, userId),
            DbHelper.P("@start", SqlDbType.Date, new DateTime(year, 1, 1)),
            DbHelper.P("@end", SqlDbType.Date, new DateTime(year + 1, 1, 1))
        };

        /// <summary>Kullanıcının log tuttuğu yıllar (yeniden eskiye).</summary>
        public Task<List<int>> GetYearsAsync(int userId)
        {
            return _db.QueryAsync(
                "SELECT DISTINCT YEAR(WatchedDate) AS Y FROM dbo.DiaryLogs WHERE UserId = @userId ORDER BY Y DESC;",
                r => r.GetInt("Y"), DbHelper.P("@userId", SqlDbType.Int, userId));
        }

        public async Task<YearSummary> GetSummaryAsync(int userId, int year)
        {
            const string sql = @"
SELECT COUNT(*) AS Logs,
       COUNT(DISTINCT l.FilmId) AS DistinctFilms,
       ISNULL(SUM(CAST(f.DurationMinutes AS INT)), 0) AS Minutes,
       AVG(CAST(l.Rating AS DECIMAL(4,2))) AS AvgRating,
       SUM(CASE WHEN l.ReviewText IS NOT NULL AND LEN(LTRIM(RTRIM(l.ReviewText))) > 0 THEN 1 ELSE 0 END) AS Reviews,
       SUM(CASE WHEN l.IsRewatch = 1 THEN 1 ELSE 0 END) AS Rewatches,
       COUNT(DISTINCT l.WatchedDate) AS ActiveDays
FROM dbo.DiaryLogs l
INNER JOIN dbo.Films f ON f.FilmId = l.FilmId
WHERE l.UserId = @userId AND l.WatchedDate >= @start AND l.WatchedDate < @end;";
            var rows = await _db.QueryAsync(sql, r => new YearSummary
            {
                Logs = r.GetInt("Logs"),
                DistinctFilms = r.GetInt("DistinctFilms"),
                Minutes = r.GetInt("Minutes"),
                AvgRating = r.GetDecOrNull("AvgRating"),
                Reviews = r.IsDBNull(r.GetOrdinal("Reviews")) ? 0 : r.GetInt("Reviews"),
                Rewatches = r.IsDBNull(r.GetOrdinal("Rewatches")) ? 0 : r.GetInt("Rewatches"),
                ActiveDays = r.GetInt("ActiveDays")
            }, YearParams(userId, year));
            return rows.FirstOrDefault() ?? new YearSummary();
        }

        /// <summary>Ay ay log sayısı (GROUP BY MONTH). Boş aylar 0 olarak döner.</summary>
        public async Task<int[]> GetMonthlyAsync(int userId, int year)
        {
            var rows = await _db.QueryAsync(@"
SELECT MONTH(WatchedDate) AS M, COUNT(*) AS Cnt
FROM dbo.DiaryLogs
WHERE UserId = @userId AND WatchedDate >= @start AND WatchedDate < @end
GROUP BY MONTH(WatchedDate);",
                r => (M: r.GetInt("M"), Cnt: r.GetInt("Cnt")), YearParams(userId, year));
            var months = new int[12];
            foreach (var row in rows)
            {
                months[row.M - 1] = row.Cnt;
            }
            return months;
        }

        public Task<List<RankItem>> GetTopGenresAsync(int userId, int year, int count)
        {
            const string sql = @"
SELECT TOP (@count) g.GenreId AS Id, g.GenreName AS Name, COUNT(*) AS Cnt, AVG(CAST(l.Rating AS DECIMAL(4,2))) AS AvgRating
FROM dbo.DiaryLogs l
INNER JOIN dbo.FilmGenres fg ON fg.FilmId = l.FilmId
INNER JOIN dbo.Genres g ON g.GenreId = fg.GenreId
WHERE l.UserId = @userId AND l.WatchedDate >= @start AND l.WatchedDate < @end
GROUP BY g.GenreId, g.GenreName
ORDER BY Cnt DESC, AvgRating DESC, g.GenreName;";
            return _db.QueryAsync(sql, MapRank, WithCount(YearParams(userId, year), count));
        }

        public Task<List<RankItem>> GetTopDirectorsAsync(int userId, int year, int count)
        {
            const string sql = @"
SELECT TOP (@count) d.DirectorId AS Id, d.FullName AS Name, COUNT(*) AS Cnt, AVG(CAST(l.Rating AS DECIMAL(4,2))) AS AvgRating
FROM dbo.DiaryLogs l
INNER JOIN dbo.Films f ON f.FilmId = l.FilmId
INNER JOIN dbo.Directors d ON d.DirectorId = f.DirectorId
WHERE l.UserId = @userId AND l.WatchedDate >= @start AND l.WatchedDate < @end
GROUP BY d.DirectorId, d.FullName
ORDER BY Cnt DESC, AvgRating DESC, d.FullName;";
            return _db.QueryAsync(sql, MapRank, WithCount(YearParams(userId, year), count));
        }

        public Task<List<YearFilmItem>> GetTopRatedAsync(int userId, int year, int count)
        {
            const string sql = @"
SELECT TOP (@count) f.FilmId, f.Title, f.ReleaseYear, f.DurationMinutes, f.PosterUrl,
       MAX(l.WatchedDate) AS WatchedDate, MAX(l.Rating) AS Rating
FROM dbo.DiaryLogs l
INNER JOIN dbo.Films f ON f.FilmId = l.FilmId
WHERE l.UserId = @userId AND l.WatchedDate >= @start AND l.WatchedDate < @end
GROUP BY f.FilmId, f.Title, f.ReleaseYear, f.DurationMinutes, f.PosterUrl
ORDER BY MAX(l.Rating) DESC, MAX(l.WatchedDate) DESC;";
            return _db.QueryAsync(sql, MapFilm, WithCount(YearParams(userId, year), count));
        }

        /// <summary>Yılın ilk, son ve en uzun filmi (üç sabit sorgu; sıralama sütunu kullanıcıdan gelmez).</summary>
        public async Task<(YearFilmItem? First, YearFilmItem? Last, YearFilmItem? Longest)> GetHighlightsAsync(int userId, int year)
        {
            const string select = @"
SELECT TOP (1) f.FilmId, f.Title, f.ReleaseYear, f.DurationMinutes, f.PosterUrl, l.WatchedDate, l.Rating
FROM dbo.DiaryLogs l
INNER JOIN dbo.Films f ON f.FilmId = l.FilmId
WHERE l.UserId = @userId AND l.WatchedDate >= @start AND l.WatchedDate < @end
ORDER BY ";
            var first = await _db.QueryFirstOrDefaultAsync(select + "l.WatchedDate ASC, l.LogId ASC;", MapFilm, YearParams(userId, year));
            var last = await _db.QueryFirstOrDefaultAsync(select + "l.WatchedDate DESC, l.LogId DESC;", MapFilm, YearParams(userId, year));
            var longest = await _db.QueryFirstOrDefaultAsync(select + "f.DurationMinutes DESC, l.WatchedDate ASC;", MapFilm, YearParams(userId, year));
            return (first, last, longest);
        }

        public async Task<Dictionary<decimal, int>> GetRatingDistributionAsync(int userId, int year)
        {
            var rows = await _db.QueryAsync(@"
SELECT Rating, COUNT(*) AS Cnt
FROM dbo.DiaryLogs
WHERE UserId = @userId AND WatchedDate >= @start AND WatchedDate < @end
GROUP BY Rating;",
                r => (Rating: r.GetDec("Rating"), Cnt: r.GetInt("Cnt")), YearParams(userId, year));
            var result = new Dictionary<decimal, int>();
            for (int half = 1; half <= 10; half++)
            {
                result[half / 2m] = 0;
            }
            foreach (var row in rows)
            {
                result[row.Rating] = row.Cnt;
            }
            return result;
        }

        // ---------- Etkileşimli grafik verisi ----------

        /// <summary>Ay ay: log sayısı, toplam dakika ve ortalama puan (12 eleman; boş aylar 0/null).</summary>
        public async Task<ChartMonth[]> GetMonthlyDetailAsync(int userId, int year)
        {
            var rows = await _db.QueryAsync(@"
SELECT MONTH(l.WatchedDate) AS M, COUNT(*) AS Logs, SUM(f.DurationMinutes) AS Minutes,
       AVG(CAST(l.Rating AS DECIMAL(4,2))) AS AvgRating
FROM dbo.DiaryLogs l
INNER JOIN dbo.Films f ON f.FilmId = l.FilmId
WHERE l.UserId = @userId AND l.WatchedDate >= @start AND l.WatchedDate < @end
GROUP BY MONTH(l.WatchedDate);",
                r => (M: r.GetInt("M"), Row: new ChartMonth(r.GetInt("Logs"), r.GetInt("Minutes"), r.GetDecOrNull("AvgRating"))),
                YearParams(userId, year));
            var result = Enumerable.Range(0, 12).Select(_ => new ChartMonth(0, 0, null)).ToArray();
            foreach (var (m, row) in rows)
            {
                result[m - 1] = row;
            }
            return result;
        }

        /// <summary>
        /// Grafikte tıklanan dilimin logları: ay, puan veya tür ile süzülür.
        /// Her filtre ayrı parametre; NULL olan devre dışı kalır (SQL metni sabit).
        /// </summary>
        public Task<List<YearFilmItem>> GetLogsForSliceAsync(int userId, int year, int? month, decimal? rating, int? genreId)
        {
            var ps = new List<SqlParameter>(YearParams(userId, year))
            {
                DbHelper.P("@month", SqlDbType.Int, month),
                DbHelper.P("@rating", SqlDbType.Decimal, rating),
                DbHelper.P("@genreId", SqlDbType.Int, genreId)
            };
            ps[^2].Precision = 2; ps[^2].Scale = 1;
            return _db.QueryAsync(@"
SELECT TOP (100) f.FilmId, f.Title, f.ReleaseYear, f.DurationMinutes, f.PosterUrl, l.WatchedDate, l.Rating
FROM dbo.DiaryLogs l
INNER JOIN dbo.Films f ON f.FilmId = l.FilmId
WHERE l.UserId = @userId AND l.WatchedDate >= @start AND l.WatchedDate < @end
  AND (@month IS NULL OR MONTH(l.WatchedDate) = @month)
  AND (@rating IS NULL OR l.Rating = @rating)
  AND (@genreId IS NULL OR EXISTS (SELECT 1 FROM dbo.FilmGenres fg WHERE fg.FilmId = f.FilmId AND fg.GenreId = @genreId))
ORDER BY l.WatchedDate DESC, l.LogId DESC;",
                MapFilm, ps.ToArray());
        }

        // ---------- Hedefler ----------

        public async Task<int?> GetGoalAsync(int userId, int year)
        {
            int target = await _db.ScalarAsync<int>(
                "SELECT TargetCount FROM dbo.UserGoals WHERE UserId = @userId AND GoalYear = @year;",
                DbHelper.P("@userId", SqlDbType.Int, userId),
                DbHelper.P("@year", SqlDbType.SmallInt, (short)year));
            return target > 0 ? target : null;
        }

        /// <summary>Hedefi ekler veya günceller (tek MERGE'siz komut: önce UPDATE, satır yoksa INSERT).</summary>
        public Task<int> SetGoalAsync(int userId, int year, int target)
        {
            return _db.ExecuteAsync(@"
UPDATE dbo.UserGoals SET TargetCount = @target, UpdatedAt = SYSDATETIME()
WHERE UserId = @userId AND GoalYear = @year;
IF @@ROWCOUNT = 0
    INSERT INTO dbo.UserGoals (UserId, GoalYear, TargetCount) VALUES (@userId, @year, @target);",
                DbHelper.P("@userId", SqlDbType.Int, userId),
                DbHelper.P("@year", SqlDbType.SmallInt, (short)year),
                DbHelper.P("@target", SqlDbType.Int, target));
        }

        public Task<int> DeleteGoalAsync(int userId, int year)
        {
            return _db.ExecuteAsync("DELETE FROM dbo.UserGoals WHERE UserId = @userId AND GoalYear = @year;",
                DbHelper.P("@userId", SqlDbType.Int, userId),
                DbHelper.P("@year", SqlDbType.SmallInt, (short)year));
        }

        // ---------- Rozetler ----------

        /// <summary>Rozetler için gereken tüm sayılar tek sorguda (alt sorgular).</summary>
        public async Task<BadgeMetrics> GetBadgeMetricsAsync(int userId)
        {
            const string sql = @"
SELECT
  (SELECT COUNT(*) FROM dbo.DiaryLogs WHERE UserId = @userId) AS Logs,
  (SELECT COUNT(DISTINCT FilmId) FROM dbo.DiaryLogs WHERE UserId = @userId) AS Films,
  (SELECT COUNT(*) FROM dbo.DiaryLogs WHERE UserId = @userId
      AND ReviewText IS NOT NULL AND LEN(LTRIM(RTRIM(ReviewText))) > 0) AS Reviews,
  (SELECT COUNT(DISTINCT fg.GenreId) FROM dbo.DiaryLogs l
      INNER JOIN dbo.FilmGenres fg ON fg.FilmId = l.FilmId WHERE l.UserId = @userId) AS Genres,
  (SELECT COUNT(DISTINCT l.FilmId) FROM dbo.DiaryLogs l
      INNER JOIN dbo.Films f ON f.FilmId = l.FilmId WHERE l.UserId = @userId AND f.ReleaseYear < 1970) AS Classics,
  (SELECT ISNULL(MAX(x.Cnt), 0) FROM (
      SELECT COUNT(DISTINCT l.FilmId) AS Cnt FROM dbo.DiaryLogs l
      INNER JOIN dbo.Films f ON f.FilmId = l.FilmId WHERE l.UserId = @userId GROUP BY f.DirectorId) x) AS SameDirectorMax,
  (SELECT ISNULL(MAX(x.Cnt), 0) FROM (
      SELECT COUNT(*) AS Cnt FROM dbo.DiaryLogs WHERE UserId = @userId
      GROUP BY YEAR(WatchedDate), MONTH(WatchedDate)) x) AS BusiestMonth,
  (SELECT COUNT(*) FROM dbo.UserFollows uf INNER JOIN dbo.Users u ON u.UserId = uf.FolloweeId
      WHERE uf.FollowerId = @userId AND u.IsActive = 1) AS Following,
  (SELECT COUNT(*) FROM dbo.UserFollows uf INNER JOIN dbo.Users u ON u.UserId = uf.FollowerId
      WHERE uf.FolloweeId = @userId AND u.IsActive = 1) AS Followers,
  (SELECT COUNT(*) FROM dbo.UserLists WHERE UserId = @userId) AS Lists,
  (SELECT COUNT(*) FROM dbo.LogLikes ll INNER JOIN dbo.DiaryLogs l ON l.LogId = ll.LogId
      WHERE l.UserId = @userId AND ll.UserId <> @userId) AS LikesReceived,
  (SELECT COUNT(*) FROM dbo.UserGoals g WHERE g.UserId = @userId
      AND (SELECT COUNT(*) FROM dbo.DiaryLogs l WHERE l.UserId = @userId
             AND l.WatchedDate >= DATEFROMPARTS(g.GoalYear, 1, 1)
             AND l.WatchedDate < DATEFROMPARTS(g.GoalYear + 1, 1, 1)) >= g.TargetCount) AS GoalsReached;";
            var rows = await _db.QueryAsync(sql, r => new BadgeMetrics
            {
                Logs = r.GetInt("Logs"),
                Films = r.GetInt("Films"),
                Reviews = r.GetInt("Reviews"),
                Genres = r.GetInt("Genres"),
                Classics = r.GetInt("Classics"),
                SameDirectorMax = r.GetInt("SameDirectorMax"),
                BusiestMonth = r.GetInt("BusiestMonth"),
                Following = r.GetInt("Following"),
                Followers = r.GetInt("Followers"),
                Lists = r.GetInt("Lists"),
                LikesReceived = r.GetInt("LikesReceived"),
                GoalsReached = r.GetInt("GoalsReached")
            }, DbHelper.P("@userId", SqlDbType.Int, userId));
            return rows.FirstOrDefault() ?? new BadgeMetrics();
        }

        /// <summary>Rozet tanımları: sabit kurallar, ilerleme ham sayılardan hesaplanır.</summary>
        public static List<Badge> BuildBadges(BadgeMetrics m) => new()
        {
            new("first",     "İlk Adım",          "İlk filmini logla",                       "bi-flag",            "#3ddc97", m.Logs, 1),
            new("cinephile", "Sinefil",           "10 farklı film izle",                     "bi-film",            "#4dabf7", m.Films, 10),
            new("marathon",  "Maratoncu",         "50 farklı film izle",                     "bi-trophy",          "#ffd43b", m.Films, 50),
            new("critic",    "Eleştirmen",        "5 inceleme yaz",                          "bi-pencil-square",   "#ff922b", m.Reviews, 5),
            new("pen",       "Kalem Ustası",      "20 inceleme yaz",                         "bi-vector-pen",      "#f06595", m.Reviews, 20),
            new("explorer",  "Tür Gezgini",       "8 farklı türde film izle",                "bi-compass",         "#20c997", m.Genres, 8),
            new("classic",   "Klasik Avcısı",     "1970 öncesi 3 film izle",                 "bi-hourglass-split", "#c0a062", m.Classics, 3),
            new("auteur",    "Yönetmen Sadakati", "Aynı yönetmenden 3 film izle",            "bi-camera-reels",    "#9775fa", m.SameDirectorMax, 3),
            new("binge",     "Film Ayı",          "Bir ayda 5 film logla",                   "bi-calendar-heart",  "#ff6b6b", m.BusiestMonth, 5),
            new("social",    "Sosyal Kelebek",    "3 kişiyi takip et",                       "bi-people",          "#74c0fc", m.Following, 3),
            new("popular",   "Popüler",           "3 takipçiye ulaş",                        "bi-star",            "#fcc419", m.Followers, 3),
            new("liked",     "Beğenilen Kalem",   "Loglarına başkalarından 5 beğeni al",     "bi-heart",           "#fa5252", m.LikesReceived, 5),
            new("curator",   "Küratör",           "2 liste oluştur",                         "bi-collection",      "#63e6be", m.Lists, 2),
            new("goal",      "Hedef Tamam",       "Bir yıllık izleme hedefini tamamla",      "bi-bullseye",        "#51cf66", m.GoalsReached, 1)
        };

        private static SqlParameter[] WithCount(SqlParameter[] ps, int count) =>
            ps.Append(DbHelper.P("@count", SqlDbType.Int, count)).ToArray();

        private static RankItem MapRank(SqlDataReader r) => new()
        {
            Id = r.GetInt("Id"),
            Name = r.GetStr("Name"),
            Count = r.GetInt("Cnt"),
            AvgRating = r.GetDecOrNull("AvgRating")
        };

        private static YearFilmItem MapFilm(SqlDataReader r) => new()
        {
            FilmId = r.GetInt("FilmId"),
            Title = r.GetStr("Title"),
            ReleaseYear = r.GetInt("ReleaseYear"),
            DurationMinutes = r.GetInt("DurationMinutes"),
            PosterUrl = r.GetStrOrNull("PosterUrl"),
            WatchedDate = r.GetDate("WatchedDate"),
            Rating = r.GetDec("Rating")
        };
    }
}
