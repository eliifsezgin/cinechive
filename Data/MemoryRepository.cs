using System.Data;
using Cinechive.ViewModels;
using Microsoft.Data.SqlClient;

namespace Cinechive.Data
{
    /// <summary>
    /// Anı günlüğü okuma işlemleri. Bütün sorgular l.UserId = @userId koşulu taşır: anılar yalnızca sahibine görünür.
    /// Yazma, kaydın kendisiyle aynı transaction içinde DiaryRepository'de yapılır.
    /// </summary>
    public class MemoryRepository
    {
        private readonly DbHelper _db;

        public MemoryRepository(DbHelper db)
        {
            _db = db;
        }

        private const string Columns = @"l.LogId, l.FilmId, f.Title, f.ReleaseYear, f.PosterUrl, l.WatchedDate, l.Rating,
       m.Company, m.Place, m.Mood, m.Note";

        private static MemoryItem Map(SqlDataReader r) => new()
        {
            LogId = r.GetInt("LogId"),
            FilmId = r.GetInt("FilmId"),
            FilmTitle = r.GetStr("Title"),
            ReleaseYear = r.GetInt("ReleaseYear"),
            PosterUrl = r.GetStrOrNull("PosterUrl"),
            WatchedDate = r.GetDate("WatchedDate"),
            Rating = r.GetDec("Rating"),
            Memory = new LogMemory
            {
                Company = r.GetStrOrNull("Company"),
                Place = r.GetStrOrNull("Place"),
                Mood = r.GetIntOrNull("Mood"),
                Note = r.GetStrOrNull("Note")
            }
        };

        /// <summary>Tek kaydın anısı; kayıt başkasınınsa veya anı yoksa null.</summary>
        public Task<LogMemory?> GetAsync(int logId, int userId)
        {
            return _db.QueryFirstOrDefaultAsync(@"
SELECT m.Company, m.Place, m.Mood, m.Note
FROM dbo.LogMemories m INNER JOIN dbo.DiaryLogs l ON l.LogId = m.LogId
WHERE m.LogId = @id AND l.UserId = @userId;",
                r => new LogMemory
                {
                    Company = r.GetStrOrNull("Company"),
                    Place = r.GetStrOrNull("Place"),
                    Mood = r.GetIntOrNull("Mood"),
                    Note = r.GetStrOrNull("Note")
                },
                DbHelper.P("@id", SqlDbType.Int, logId),
                DbHelper.P("@userId", SqlDbType.Int, userId));
        }

        /// <summary>Kullanıcının anı eklediği kayıtlar, yeniden eskiye (kişisel liste; en fazla 2000).</summary>
        public Task<List<MemoryItem>> GetAllAsync(int userId)
        {
            return _db.QueryAsync("SELECT TOP (2000) " + Columns + @"
FROM dbo.LogMemories m
INNER JOIN dbo.DiaryLogs l ON l.LogId = m.LogId
INNER JOIN dbo.Films f ON f.FilmId = l.FilmId
WHERE l.UserId = @userId
ORDER BY l.WatchedDate DESC, l.LogId DESC;", Map,
                DbHelper.P("@userId", SqlDbType.Int, userId));
        }

        /// <summary>Henüz anı eklenmemiş son kayıtlar.</summary>
        public Task<List<MemoryItem>> GetWithoutMemoryAsync(int userId, int count)
        {
            return _db.QueryAsync("SELECT TOP (@count) " + Columns + @"
FROM dbo.DiaryLogs l
INNER JOIN dbo.Films f ON f.FilmId = l.FilmId
LEFT JOIN dbo.LogMemories m ON m.LogId = l.LogId
WHERE l.UserId = @userId AND m.LogId IS NULL
ORDER BY l.WatchedDate DESC, l.LogId DESC;", Map,
                DbHelper.P("@userId", SqlDbType.Int, userId),
                DbHelper.P("@count", SqlDbType.Int, count));
        }

        /// <summary>
        /// Yıl dönümü bugün veya en fazla 3 gün önce/sonra olan eski izlemeler (anısı olmasa da).
        /// Yılbaşı çevresinde de çalışması için komşu yıllar birlikte denenir.
        /// </summary>
        public Task<List<MemoryItem>> GetOnThisDayAsync(int userId, DateTime today, int count)
        {
            return _db.QueryAsync("SELECT TOP (@count) " + Columns + @", y.Years, DATEDIFF(DAY, @today, d.Anniversary) AS DayOffset
FROM dbo.DiaryLogs l
INNER JOIN dbo.Films f ON f.FilmId = l.FilmId
LEFT JOIN dbo.LogMemories m ON m.LogId = l.LogId
CROSS JOIN (VALUES (-1), (0), (1)) k(N)
CROSS APPLY (SELECT DATEDIFF(YEAR, l.WatchedDate, @today) + k.N AS Years) y
CROSS APPLY (SELECT DATEADD(YEAR, y.Years, l.WatchedDate) AS Anniversary) d
WHERE l.UserId = @userId AND y.Years >= 1 AND ABS(DATEDIFF(DAY, @today, d.Anniversary)) <= 3
ORDER BY ABS(DATEDIFF(DAY, @today, d.Anniversary)), CASE WHEN m.LogId IS NULL THEN 1 ELSE 0 END, l.WatchedDate DESC, l.LogId DESC;",
                r =>
                {
                    var item = Map(r);
                    item.YearsAgo = r.GetInt("Years");
                    item.DayOffset = r.GetInt("DayOffset");
                    return item;
                },
                DbHelper.P("@userId", SqlDbType.Int, userId),
                DbHelper.P("@today", SqlDbType.Date, today.Date),
                DbHelper.P("@count", SqlDbType.Int, count));
        }
    }
}
