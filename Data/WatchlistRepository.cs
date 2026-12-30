using System.Data;
using Cinechive.ViewModels;

namespace Cinechive.Data
{
    /// <summary>Watchlist tablosu: izlenecekler. Bileşik PK (UserId, FilmId) mükerrer kaydı DB'de engeller.</summary>
    public class WatchlistRepository
    {
        private readonly DbHelper _db;

        public WatchlistRepository(DbHelper db)
        {
            _db = db;
        }

        public async Task<bool> ExistsAsync(int userId, int filmId)
        {
            int count = await _db.ScalarAsync<int>("SELECT COUNT(*) FROM dbo.Watchlist WHERE UserId = @userId AND FilmId = @filmId;",
                DbHelper.P("@userId", SqlDbType.Int, userId),
                DbHelper.P("@filmId", SqlDbType.Int, filmId));
            return count > 0;
        }

        /// <summary>Ekler. Önce uygulamada kontrol edilir; zaten varsa false döner.</summary>
        public async Task<bool> AddAsync(int userId, int filmId)
        {
            if (await ExistsAsync(userId, filmId))
            {
                return false;
            }
            await _db.ExecuteAsync("INSERT INTO dbo.Watchlist (UserId, FilmId) VALUES (@userId, @filmId);",
                DbHelper.P("@userId", SqlDbType.Int, userId),
                DbHelper.P("@filmId", SqlDbType.Int, filmId));
            return true;
        }

        /// <summary>Çıkarır; yalnızca oturumdaki kullanıcının kaydı (WHERE UserId).</summary>
        public Task<int> RemoveAsync(int userId, int filmId)
        {
            return _db.ExecuteAsync("DELETE FROM dbo.Watchlist WHERE UserId = @userId AND FilmId = @filmId;",
                DbHelper.P("@userId", SqlDbType.Int, userId),
                DbHelper.P("@filmId", SqlDbType.Int, filmId));
        }

        public async Task<PagedResult<FilmShortItem>> GetForUserAsync(int userId, int page, int pageSize)
        {
            page = PagedResult<FilmShortItem>.NormalizePage(page);
            const string countSql = "SELECT COUNT(*) FROM dbo.Watchlist WHERE UserId = @userId";
            const string pageSql = @"
SELECT f.FilmId, f.Title, f.ReleaseYear, f.DurationMinutes, f.PosterUrl, d.FullName AS DirectorName, w.AddedAt
FROM dbo.Watchlist w
INNER JOIN dbo.Films f ON f.FilmId = w.FilmId
INNER JOIN dbo.Directors d ON d.DirectorId = f.DirectorId
WHERE w.UserId = @userId
ORDER BY w.AddedAt DESC, f.Title
OFFSET @offset ROWS FETCH NEXT @pageSize ROWS ONLY;";
            var (total, items) = await _db.QueryPagedAsync(countSql, pageSql, FilmRepository.MapShort,
                DbHelper.P("@userId", SqlDbType.Int, userId),
                DbHelper.P("@offset", SqlDbType.Int, (page - 1) * pageSize),
                DbHelper.P("@pageSize", SqlDbType.Int, pageSize));
            return new PagedResult<FilmShortItem>(items, total, page, pageSize);
        }
    }
}
