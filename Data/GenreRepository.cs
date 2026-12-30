using System.Data;
using Cinechive.Models;
using Microsoft.Data.SqlClient;

namespace Cinechive.Data
{
    /// <summary>Genres tablosu SQL işlemleri.</summary>
    public class GenreRepository
    {
        private readonly DbHelper _db;

        public GenreRepository(DbHelper db)
        {
            _db = db;
        }

        private static Genre Map(SqlDataReader r) => new Genre
        {
            GenreId = r.GetInt("GenreId"),
            GenreName = r.GetStr("GenreName"),
            FilmCount = r.GetInt("FilmCount")
        };

        /// <summary>Türler + her türdeki film sayısı (LEFT JOIN + GROUP BY).</summary>
        public Task<List<Genre>> GetAllAsync(string? search = null)
        {
            const string sql = @"
SELECT g.GenreId, g.GenreName, COUNT(fg.FilmId) AS FilmCount
FROM dbo.Genres g
LEFT JOIN dbo.FilmGenres fg ON fg.GenreId = g.GenreId
WHERE (@q IS NULL OR g.GenreName LIKE @q)
GROUP BY g.GenreId, g.GenreName
ORDER BY g.GenreName;";
            return _db.QueryAsync(sql, Map,
                DbHelper.P("@q", SqlDbType.NVarChar, SqlHelper.ContainsPattern(search), 80));
        }

        public Task<Genre?> GetByIdAsync(int id)
        {
            const string sql = @"
SELECT g.GenreId, g.GenreName,
       (SELECT COUNT(*) FROM dbo.FilmGenres fg WHERE fg.GenreId = g.GenreId) AS FilmCount
FROM dbo.Genres g
WHERE g.GenreId = @id;";
            return _db.QueryFirstOrDefaultAsync(sql, Map, DbHelper.P("@id", SqlDbType.Int, id));
        }

        public async Task<bool> ExistsAsync(string name, int? excludeId = null)
        {
            int count = await _db.ScalarAsync<int>(
                "SELECT COUNT(*) FROM dbo.Genres WHERE GenreName = @name AND (@excludeId IS NULL OR GenreId <> @excludeId);",
                DbHelper.P("@name", SqlDbType.NVarChar, name.Trim(), 50),
                DbHelper.P("@excludeId", SqlDbType.Int, excludeId));
            return count > 0;
        }

        public Task<int> CreateAsync(Genre g)
        {
            return _db.ExecuteAsync("INSERT INTO dbo.Genres (GenreName) VALUES (@name);",
                DbHelper.P("@name", SqlDbType.NVarChar, g.GenreName.Trim(), 50));
        }

        public Task<int> UpdateAsync(Genre g)
        {
            return _db.ExecuteAsync("UPDATE dbo.Genres SET GenreName = @name WHERE GenreId = @id;",
                DbHelper.P("@name", SqlDbType.NVarChar, g.GenreName.Trim(), 50),
                DbHelper.P("@id", SqlDbType.Int, g.GenreId));
        }

        public async Task<int> CountFilmsAsync(int id)
        {
            return await _db.ScalarAsync<int>("SELECT COUNT(*) FROM dbo.FilmGenres WHERE GenreId = @id;",
                DbHelper.P("@id", SqlDbType.Int, id));
        }

        public Task<int> DeleteAsync(int id)
        {
            return _db.ExecuteAsync("DELETE FROM dbo.Genres WHERE GenreId = @id;",
                DbHelper.P("@id", SqlDbType.Int, id));
        }
    }
}
