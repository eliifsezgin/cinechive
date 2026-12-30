using System.Data;
using Cinechive.ViewModels;

namespace Cinechive.Data
{
    /// <summary>FilmLikes tablosu: beğeniler. Bileşik PK aynı filmin iki kez beğenilmesini engeller.</summary>
    public class LikeRepository
    {
        private readonly DbHelper _db;

        public LikeRepository(DbHelper db)
        {
            _db = db;
        }

        public async Task<bool> ExistsAsync(int userId, int filmId)
        {
            int count = await _db.ScalarAsync<int>("SELECT COUNT(*) FROM dbo.FilmLikes WHERE UserId = @userId AND FilmId = @filmId;",
                DbHelper.P("@userId", SqlDbType.Int, userId),
                DbHelper.P("@filmId", SqlDbType.Int, filmId));
            return count > 0;
        }

        public async Task<bool> AddAsync(int userId, int filmId)
        {
            if (await ExistsAsync(userId, filmId))
            {
                return false;
            }
            await _db.ExecuteAsync("INSERT INTO dbo.FilmLikes (UserId, FilmId) VALUES (@userId, @filmId);",
                DbHelper.P("@userId", SqlDbType.Int, userId),
                DbHelper.P("@filmId", SqlDbType.Int, filmId));
            return true;
        }

        public Task<int> RemoveAsync(int userId, int filmId)
        {
            return _db.ExecuteAsync("DELETE FROM dbo.FilmLikes WHERE UserId = @userId AND FilmId = @filmId;",
                DbHelper.P("@userId", SqlDbType.Int, userId),
                DbHelper.P("@filmId", SqlDbType.Int, filmId));
        }

        public async Task<PagedResult<FilmShortItem>> GetForUserAsync(int userId, int page, int pageSize)
        {
            page = PagedResult<FilmShortItem>.NormalizePage(page);
            const string countSql = "SELECT COUNT(*) FROM dbo.FilmLikes WHERE UserId = @userId";
            const string pageSql = @"
SELECT f.FilmId, f.Title, f.ReleaseYear, f.DurationMinutes, f.PosterUrl, d.FullName AS DirectorName, k.LikedAt AS AddedAt
FROM dbo.FilmLikes k
INNER JOIN dbo.Films f ON f.FilmId = k.FilmId
INNER JOIN dbo.Directors d ON d.DirectorId = f.DirectorId
WHERE k.UserId = @userId
ORDER BY k.LikedAt DESC, f.Title
OFFSET @offset ROWS FETCH NEXT @pageSize ROWS ONLY;";
            var (total, items) = await _db.QueryPagedAsync(countSql, pageSql, FilmRepository.MapShort,
                DbHelper.P("@userId", SqlDbType.Int, userId),
                DbHelper.P("@offset", SqlDbType.Int, (page - 1) * pageSize),
                DbHelper.P("@pageSize", SqlDbType.Int, pageSize));
            return new PagedResult<FilmShortItem>(items, total, page, pageSize);
        }
    }
}
