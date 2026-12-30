using System.Data;
using Cinechive.Models;
using Cinechive.ViewModels;

namespace Cinechive.Data
{
    /// <summary>Kullanıcı ve admin dashboard istatistikleri: COUNT / AVG / SUM / GROUP BY / JOIN / alt sorgu.</summary>
    public class StatsRepository
    {
        private readonly DbHelper _db;

        public StatsRepository(DbHelper db)
        {
            _db = db;
        }

        /// <summary>Kullanıcının kişisel istatistikleri (tek sorguda alt sorgularla).</summary>
        public async Task<UserStats> GetUserStatsAsync(int userId)
        {
            const string sql = @"
SELECT
  (SELECT COUNT(*) FROM dbo.DiaryLogs WHERE UserId = @userId) AS TotalLogs,
  (SELECT COUNT(DISTINCT FilmId) FROM dbo.DiaryLogs WHERE UserId = @userId) AS DistinctFilms,
  (SELECT COUNT(*) FROM dbo.DiaryLogs WHERE UserId = @userId AND YEAR(WatchedDate) = YEAR(GETDATE())) AS ThisYear,
  (SELECT AVG(CAST(Rating AS DECIMAL(4,2))) FROM dbo.DiaryLogs WHERE UserId = @userId) AS AvgRating,
  (SELECT ISNULL(SUM(CAST(f.DurationMinutes AS INT)), 0)
     FROM dbo.DiaryLogs l INNER JOIN dbo.Films f ON f.FilmId = l.FilmId
    WHERE l.UserId = @userId) AS TotalMinutes,
  (SELECT COUNT(*) FROM dbo.Watchlist WHERE UserId = @userId) AS WatchlistCount,
  (SELECT COUNT(*) FROM dbo.FilmLikes WHERE UserId = @userId) AS LikeCount,
  (SELECT COUNT(*) FROM dbo.UserLists WHERE UserId = @userId) AS ListCount;";
            var rows = await _db.QueryAsync(sql, r => new UserStats
            {
                TotalLogs = r.GetInt("TotalLogs"),
                DistinctFilms = r.GetInt("DistinctFilms"),
                ThisYear = r.GetInt("ThisYear"),
                AvgRating = r.GetDecOrNull("AvgRating"),
                TotalMinutes = r.GetInt("TotalMinutes"),
                WatchlistCount = r.GetInt("WatchlistCount"),
                LikeCount = r.GetInt("LikeCount"),
                ListCount = r.GetInt("ListCount")
            }, DbHelper.P("@userId", SqlDbType.Int, userId));
            return rows.FirstOrDefault() ?? new UserStats();
        }

        /// <summary>Kullanıcının en yüksek puan verdiği filmler (GROUP BY + MAX).</summary>
        public Task<List<FilmStatItem>> GetUserTopRatedAsync(int userId, int count)
        {
            const string sql = @"
SELECT TOP (@count) f.FilmId, f.Title, f.ReleaseYear, f.PosterUrl, COUNT(*) AS LogCount, MAX(l.Rating) AS AvgRating
FROM dbo.DiaryLogs l
INNER JOIN dbo.Films f ON f.FilmId = l.FilmId
WHERE l.UserId = @userId
GROUP BY f.FilmId, f.Title, f.ReleaseYear, f.PosterUrl
ORDER BY MAX(l.Rating) DESC, MAX(l.WatchedDate) DESC;";
            return _db.QueryAsync(sql, MapFilmStat,
                DbHelper.P("@count", SqlDbType.Int, count),
                DbHelper.P("@userId", SqlDbType.Int, userId));
        }

        /// <summary>Kullanıcının izlediği filmlerin tür dağılımı (JOIN + GROUP BY).</summary>
        public Task<List<GenreCount>> GetUserGenreDistributionAsync(int userId)
        {
            const string sql = @"
SELECT g.GenreName, COUNT(*) AS Cnt
FROM dbo.DiaryLogs l
INNER JOIN dbo.FilmGenres fg ON fg.FilmId = l.FilmId
INNER JOIN dbo.Genres g ON g.GenreId = fg.GenreId
WHERE l.UserId = @userId
GROUP BY g.GenreName
ORDER BY Cnt DESC, g.GenreName;";
            return _db.QueryAsync(sql, r => new GenreCount { GenreName = r.GetStr("GenreName"), Count = r.GetInt("Cnt") },
                DbHelper.P("@userId", SqlDbType.Int, userId));
        }

        private static FilmStatItem MapFilmStat(Microsoft.Data.SqlClient.SqlDataReader r) => new FilmStatItem
        {
            FilmId = r.GetInt("FilmId"),
            Title = r.GetStr("Title"),
            ReleaseYear = r.GetInt("ReleaseYear"),
            PosterUrl = r.GetStrOrNull("PosterUrl"),
            LogCount = r.GetInt("LogCount"),
            AvgRating = r.GetDecOrNull("AvgRating")
        };

        /// <summary>Admin dashboard: genel sayılar + top listeler + son kayıtlar + aylık log grafiği.</summary>
        public async Task<AdminDashboardViewModel> GetAdminDashboardAsync()
        {
            var vm = new AdminDashboardViewModel();
            const string countsSql = @"
SELECT
  (SELECT COUNT(*) FROM dbo.Users) AS TotalUsers,
  (SELECT COUNT(*) FROM dbo.Users WHERE IsActive = 1) AS ActiveUsers,
  (SELECT COUNT(*) FROM dbo.Users WHERE IsActive = 0) AS PassiveUsers,
  (SELECT COUNT(*) FROM dbo.Users u INNER JOIN dbo.Roles r ON r.RoleId = u.RoleId WHERE r.RoleName = N'Admin') AS AdminCount,
  (SELECT COUNT(*) FROM dbo.Films) AS TotalFilms,
  (SELECT COUNT(*) FROM dbo.Directors) AS TotalDirectors,
  (SELECT COUNT(*) FROM dbo.Genres) AS TotalGenres,
  (SELECT COUNT(*) FROM dbo.DiaryLogs) AS TotalLogs,
  (SELECT COUNT(*) FROM dbo.DiaryLogs WHERE CAST(CreatedAt AS DATE) = CAST(GETDATE() AS DATE)) AS TodayLogs,
  (SELECT COUNT(*) FROM dbo.DiaryLogs WHERE YEAR(CreatedAt) = YEAR(GETDATE()) AND MONTH(CreatedAt) = MONTH(GETDATE())) AS MonthLogs,
  (SELECT COUNT(*) FROM dbo.DiaryLogs WHERE ReviewText IS NOT NULL) AS TotalReviews,
  (SELECT AVG(CAST(Rating AS DECIMAL(4,2))) FROM dbo.DiaryLogs) AS SiteAvgRating;";
            var rows = await _db.QueryAsync(countsSql, r => new
            {
                TotalUsers = r.GetInt("TotalUsers"),
                ActiveUsers = r.GetInt("ActiveUsers"),
                PassiveUsers = r.GetInt("PassiveUsers"),
                AdminCount = r.GetInt("AdminCount"),
                TotalFilms = r.GetInt("TotalFilms"),
                TotalDirectors = r.GetInt("TotalDirectors"),
                TotalGenres = r.GetInt("TotalGenres"),
                TotalLogs = r.GetInt("TotalLogs"),
                TodayLogs = r.GetInt("TodayLogs"),
                MonthLogs = r.GetInt("MonthLogs"),
                TotalReviews = r.GetInt("TotalReviews"),
                SiteAvgRating = r.GetDecOrNull("SiteAvgRating")
            });
            var c = rows.First();
            vm.TotalUsers = c.TotalUsers;
            vm.ActiveUsers = c.ActiveUsers;
            vm.PassiveUsers = c.PassiveUsers;
            vm.AdminCount = c.AdminCount;
            vm.TotalFilms = c.TotalFilms;
            vm.TotalDirectors = c.TotalDirectors;
            vm.TotalGenres = c.TotalGenres;
            vm.TotalLogs = c.TotalLogs;
            vm.TodayLogs = c.TodayLogs;
            vm.MonthLogs = c.MonthLogs;
            vm.TotalReviews = c.TotalReviews;
            vm.SiteAvgRating = c.SiteAvgRating;

            // En çok loglanan 5 film
            vm.TopLogged = await _db.QueryAsync(@"
SELECT TOP 5 f.FilmId, f.Title, f.ReleaseYear, f.PosterUrl, COUNT(l.LogId) AS LogCount, AVG(CAST(l.Rating AS DECIMAL(4,2))) AS AvgRating
FROM dbo.Films f
INNER JOIN dbo.DiaryLogs l ON l.FilmId = f.FilmId
GROUP BY f.FilmId, f.Title, f.ReleaseYear, f.PosterUrl
ORDER BY COUNT(l.LogId) DESC, f.Title;", MapFilmStat);

            // En yüksek ortalama puanlı 5 film (en az 1 log)
            vm.TopRated = await _db.QueryAsync(@"
SELECT TOP 5 f.FilmId, f.Title, f.ReleaseYear, f.PosterUrl, COUNT(l.LogId) AS LogCount, AVG(CAST(l.Rating AS DECIMAL(4,2))) AS AvgRating
FROM dbo.Films f
INNER JOIN dbo.DiaryLogs l ON l.FilmId = f.FilmId
GROUP BY f.FilmId, f.Title, f.ReleaseYear, f.PosterUrl
HAVING COUNT(l.LogId) >= 1
ORDER BY AVG(CAST(l.Rating AS DECIMAL(4,2))) DESC, COUNT(l.LogId) DESC, f.Title;", MapFilmStat);

            // Son kayıt olan 5 kullanıcı
            vm.RecentUsers = await _db.QueryAsync(@"
SELECT TOP 5 u.UserId, u.Username, u.FullName, u.Email, u.IsActive, u.CreatedAt, r.RoleName
FROM dbo.Users u
INNER JOIN dbo.Roles r ON r.RoleId = u.RoleId
ORDER BY u.CreatedAt DESC;", r => new User
            {
                UserId = r.GetInt("UserId"),
                Username = r.GetStr("Username"),
                FullName = r.GetStr("FullName"),
                Email = r.GetStr("Email"),
                IsActive = r.GetBool("IsActive"),
                CreatedAt = r.GetDate("CreatedAt"),
                RoleName = r.GetStr("RoleName")
            });

            // Son 6 ayın izleme (WatchedDate) sayıları
            var monthly = await _db.QueryAsync(@"
SELECT YEAR(WatchedDate) AS Y, MONTH(WatchedDate) AS M, COUNT(*) AS Cnt
FROM dbo.DiaryLogs
WHERE WatchedDate >= DATEADD(MONTH, -5, DATEFROMPARTS(YEAR(GETDATE()), MONTH(GETDATE()), 1))
GROUP BY YEAR(WatchedDate), MONTH(WatchedDate);", r => (Y: r.GetInt("Y"), M: r.GetInt("M"), Cnt: r.GetInt("Cnt")));

            var culture = new System.Globalization.CultureInfo("tr-TR");
            var start = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1).AddMonths(-5);
            for (int i = 0; i < 6; i++)
            {
                var month = start.AddMonths(i);
                var found = monthly.FirstOrDefault(x => x.Y == month.Year && x.M == month.Month);
                vm.MonthlyLogs.Add(new MonthCount { Label = month.ToString("MMM yyyy", culture), Count = found.Cnt });
            }
            return vm;
        }
    }
}
