using System.Data;
using Cinechive.Models;
using Microsoft.Data.SqlClient;

namespace Cinechive.Data
{
    /// <summary>Directors tablosu SQL işlemleri.</summary>
    public class DirectorRepository
    {
        private readonly DbHelper _db;

        public DirectorRepository(DbHelper db)
        {
            _db = db;
        }

        private static readonly Dictionary<string, string> Sorts = new(StringComparer.OrdinalIgnoreCase)
        {
            ["name"] = "d.FullName ASC",
            ["name_desc"] = "d.FullName DESC",
            ["films_desc"] = "FilmCount DESC, d.FullName ASC",
            ["birth"] = "d.BirthYear ASC"
        };

        private static Director Map(SqlDataReader r) => new Director
        {
            DirectorId = r.GetInt("DirectorId"),
            FullName = r.GetStr("FullName"),
            BirthYear = r.GetIntOrNull("BirthYear"),
            Country = r.GetStrOrNull("Country"),
            FilmCount = r.GetInt("FilmCount")
        };

        /// <summary>Yönetmenler + film sayıları: LEFT JOIN + GROUP BY + COUNT.</summary>
        public Task<List<Director>> GetAllAsync(string? search = null, string? sort = null)
        {
            string orderBy = Sorts.TryGetValue(sort ?? "", out var s) ? s : Sorts["name"];
            string sql = @"
SELECT d.DirectorId, d.FullName, d.BirthYear, d.Country, COUNT(f.FilmId) AS FilmCount
FROM dbo.Directors d
LEFT JOIN dbo.Films f ON f.DirectorId = d.DirectorId
WHERE (@q IS NULL OR d.FullName LIKE @q OR d.Country LIKE @q)
GROUP BY d.DirectorId, d.FullName, d.BirthYear, d.Country
ORDER BY " + orderBy + ";";
            return _db.QueryAsync(sql, Map,
                DbHelper.P("@q", SqlDbType.NVarChar, SqlHelper.ContainsPattern(search), 120));
        }

        public Task<Director?> GetByIdAsync(int id)
        {
            const string sql = @"
SELECT d.DirectorId, d.FullName, d.BirthYear, d.Country,
       (SELECT COUNT(*) FROM dbo.Films f WHERE f.DirectorId = d.DirectorId) AS FilmCount
FROM dbo.Directors d
WHERE d.DirectorId = @id;";
            return _db.QueryFirstOrDefaultAsync(sql, Map, DbHelper.P("@id", SqlDbType.Int, id));
        }

        /// <summary>Aynı isimde başka yönetmen var mı?</summary>
        public async Task<bool> ExistsAsync(string fullName, int? excludeId = null)
        {
            int count = await _db.ScalarAsync<int>(
                "SELECT COUNT(*) FROM dbo.Directors WHERE FullName = @name AND (@excludeId IS NULL OR DirectorId <> @excludeId);",
                DbHelper.P("@name", SqlDbType.NVarChar, fullName.Trim(), 100),
                DbHelper.P("@excludeId", SqlDbType.Int, excludeId));
            return count > 0;
        }

        public Task<int> CreateAsync(Director d)
        {
            return _db.ExecuteAsync(
                "INSERT INTO dbo.Directors (FullName, BirthYear, Country) VALUES (@name, @birthYear, @country);",
                DbHelper.P("@name", SqlDbType.NVarChar, d.FullName.Trim(), 100),
                DbHelper.P("@birthYear", SqlDbType.SmallInt, d.BirthYear),
                DbHelper.P("@country", SqlDbType.NVarChar, string.IsNullOrWhiteSpace(d.Country) ? null : d.Country.Trim(), 60));
        }

        /// <summary>
        /// Adı verilen yönetmeni bulur; yoksa ekler ve kimliğini döndürür (TMDB'den film eklerken).
        /// Tek komut: önce arama, bulunamazsa INSERT ... OUTPUT.
        /// </summary>
        public Task<int> GetOrCreateIdAsync(string fullName)
        {
            const string sql = @"
DECLARE @id INT = (SELECT TOP (1) DirectorId FROM dbo.Directors WHERE FullName = @name ORDER BY DirectorId);
IF @id IS NULL
BEGIN
    INSERT INTO dbo.Directors (FullName) VALUES (@name);
    SET @id = CAST(SCOPE_IDENTITY() AS INT);
END
SELECT @id;";
            return _db.ScalarAsync<int>(sql, DbHelper.P("@name", SqlDbType.NVarChar, fullName.Trim(), 100));
        }

        public Task<int> UpdateAsync(Director d)
        {
            return _db.ExecuteAsync(
                "UPDATE dbo.Directors SET FullName = @name, BirthYear = @birthYear, Country = @country WHERE DirectorId = @id;",
                DbHelper.P("@name", SqlDbType.NVarChar, d.FullName.Trim(), 100),
                DbHelper.P("@birthYear", SqlDbType.SmallInt, d.BirthYear),
                DbHelper.P("@country", SqlDbType.NVarChar, string.IsNullOrWhiteSpace(d.Country) ? null : d.Country.Trim(), 60),
                DbHelper.P("@id", SqlDbType.Int, d.DirectorId));
        }

        public async Task<int> CountFilmsAsync(int id)
        {
            return await _db.ScalarAsync<int>("SELECT COUNT(*) FROM dbo.Films WHERE DirectorId = @id;",
                DbHelper.P("@id", SqlDbType.Int, id));
        }

        /// <summary>Silme. Filmi olan yönetmen FK (NO ACTION) nedeniyle silinemez; controller önceden kontrol eder.</summary>
        public Task<int> DeleteAsync(int id)
        {
            return _db.ExecuteAsync("DELETE FROM dbo.Directors WHERE DirectorId = @id;",
                DbHelper.P("@id", SqlDbType.Int, id));
        }
    }
}
