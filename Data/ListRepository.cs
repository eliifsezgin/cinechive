using System.Data;
using Cinechive.Models;
using Cinechive.ViewModels;
using Microsoft.Data.SqlClient;

namespace Cinechive.Data
{
    /// <summary>
    /// UserLists / ListItems (Öncelik 2). Liste değiştiren tüm sorgular "UserId = @userId" koşulu
    /// içerir; başkasının listesi değiştirilemez.
    /// </summary>
    public class ListRepository
    {
        private readonly DbHelper _db;

        public ListRepository(DbHelper db)
        {
            _db = db;
        }

        private const string SelectList = @"
SELECT ul.ListId, ul.UserId, u.Username AS OwnerUsername, ul.ListName, ul.Description, ul.IsPublic, ul.CreatedAt,
       (SELECT COUNT(*) FROM dbo.ListItems li WHERE li.ListId = ul.ListId) AS ItemCount
FROM dbo.UserLists ul
INNER JOIN dbo.Users u ON u.UserId = ul.UserId";

        private static UserList Map(SqlDataReader r) => new UserList
        {
            ListId = r.GetInt("ListId"),
            UserId = r.GetInt("UserId"),
            OwnerUsername = r.GetStr("OwnerUsername"),
            ListName = r.GetStr("ListName"),
            Description = r.GetStrOrNull("Description"),
            IsPublic = r.GetBool("IsPublic"),
            CreatedAt = r.GetDate("CreatedAt"),
            ItemCount = r.GetInt("ItemCount")
        };

        /// <summary>Kullanıcının listeleri. onlyPublic=true ise yalnızca herkese açık olanlar.</summary>
        public Task<List<UserList>> GetForUserAsync(int ownerId, bool onlyPublic)
        {
            return _db.QueryAsync(SelectList + @"
WHERE ul.UserId = @ownerId AND (@onlyPublic = 0 OR ul.IsPublic = 1)
ORDER BY ul.CreatedAt DESC;", Map,
                DbHelper.P("@ownerId", SqlDbType.Int, ownerId),
                DbHelper.P("@onlyPublic", SqlDbType.Bit, onlyPublic));
        }

        /// <summary>Herkese açık tüm listeler (keşif için).</summary>
        public Task<List<UserList>> GetPublicAsync(int count)
        {
            return _db.QueryAsync("SELECT TOP (@count) x.* FROM (" + SelectList + @"
WHERE ul.IsPublic = 1 AND u.IsActive = 1) x ORDER BY x.CreatedAt DESC;", Map,
                DbHelper.P("@count", SqlDbType.Int, count));
        }

        public Task<UserList?> GetByIdAsync(int listId)
        {
            return _db.QueryFirstOrDefaultAsync(SelectList + " WHERE ul.ListId = @id;", Map,
                DbHelper.P("@id", SqlDbType.Int, listId));
        }

        public Task<List<ListItem>> GetItemsAsync(int listId)
        {
            const string sql = @"
SELECT li.ListId, li.FilmId, f.Title, f.ReleaseYear, f.PosterUrl, d.FullName AS DirectorName, li.Position
FROM dbo.ListItems li
INNER JOIN dbo.Films f ON f.FilmId = li.FilmId
INNER JOIN dbo.Directors d ON d.DirectorId = f.DirectorId
WHERE li.ListId = @id
ORDER BY li.Position, f.Title;";
            return _db.QueryAsync(sql, r => new ListItem
            {
                ListId = r.GetInt("ListId"),
                FilmId = r.GetInt("FilmId"),
                Title = r.GetStr("Title"),
                ReleaseYear = r.GetInt("ReleaseYear"),
                PosterUrl = r.GetStrOrNull("PosterUrl"),
                DirectorName = r.GetStr("DirectorName"),
                Position = r.GetInt("Position")
            }, DbHelper.P("@id", SqlDbType.Int, listId));
        }

        /// <summary>Kullanıcının aynı isimde başka listesi var mı?</summary>
        public async Task<bool> NameExistsAsync(int userId, string name, int? excludeListId = null)
        {
            int count = await _db.ScalarAsync<int>(@"
SELECT COUNT(*) FROM dbo.UserLists
WHERE UserId = @userId AND ListName = @name AND (@excludeId IS NULL OR ListId <> @excludeId);",
                DbHelper.P("@userId", SqlDbType.Int, userId),
                DbHelper.P("@name", SqlDbType.NVarChar, name.Trim(), 100),
                DbHelper.P("@excludeId", SqlDbType.Int, excludeListId));
            return count > 0;
        }

        public async Task<int> CreateAsync(int userId, ListFormViewModel model)
        {
            return await _db.ScalarAsync<int>(@"
INSERT INTO dbo.UserLists (UserId, ListName, Description, IsPublic)
OUTPUT INSERTED.ListId
VALUES (@userId, @name, @description, @isPublic);",
                DbHelper.P("@userId", SqlDbType.Int, userId),
                DbHelper.P("@name", SqlDbType.NVarChar, model.ListName.Trim(), 100),
                DbHelper.P("@description", SqlDbType.NVarChar, string.IsNullOrWhiteSpace(model.Description) ? null : model.Description.Trim(), 500),
                DbHelper.P("@isPublic", SqlDbType.Bit, model.IsPublic));
        }

        /// <summary>Liste güncelleme: WHERE ListId AND UserId.</summary>
        public Task<int> UpdateAsync(int userId, ListFormViewModel model)
        {
            return _db.ExecuteAsync(@"
UPDATE dbo.UserLists SET ListName = @name, Description = @description, IsPublic = @isPublic
WHERE ListId = @id AND UserId = @userId;",
                DbHelper.P("@name", SqlDbType.NVarChar, model.ListName.Trim(), 100),
                DbHelper.P("@description", SqlDbType.NVarChar, string.IsNullOrWhiteSpace(model.Description) ? null : model.Description.Trim(), 500),
                DbHelper.P("@isPublic", SqlDbType.Bit, model.IsPublic),
                DbHelper.P("@id", SqlDbType.Int, model.ListId),
                DbHelper.P("@userId", SqlDbType.Int, userId));
        }

        /// <summary>Liste silme: WHERE ListId AND UserId. Öğeler CASCADE ile silinir.</summary>
        public Task<int> DeleteAsync(int userId, int listId)
        {
            return _db.ExecuteAsync("DELETE FROM dbo.UserLists WHERE ListId = @id AND UserId = @userId;",
                DbHelper.P("@id", SqlDbType.Int, listId),
                DbHelper.P("@userId", SqlDbType.Int, userId));
        }

        /// <summary>
        /// Listeye film ekler. Transaction içinde: (1) liste bu kullanıcıya ait mi, (2) film zaten listede mi,
        /// (3) sıradaki pozisyon (MAX+1) hesaplanıp INSERT. Sonuç: "ok", "notfound", "duplicate".
        /// </summary>
        public async Task<string> AddItemAsync(int userId, int listId, int filmId)
        {
            await using SqlConnection connection = _db.CreateConnection();
            await connection.OpenAsync();
            await using SqlTransaction transaction = (SqlTransaction)await connection.BeginTransactionAsync(IsolationLevel.Serializable);
            try
            {
                await using (var own = new SqlCommand("SELECT COUNT(*) FROM dbo.UserLists WHERE ListId = @listId AND UserId = @userId;", connection, transaction))
                {
                    own.Parameters.Add(DbHelper.P("@listId", SqlDbType.Int, listId));
                    own.Parameters.Add(DbHelper.P("@userId", SqlDbType.Int, userId));
                    if (Convert.ToInt32(await own.ExecuteScalarAsync()) == 0)
                    {
                        await transaction.RollbackAsync();
                        return "notfound";
                    }
                }

                await using (var dup = new SqlCommand("SELECT COUNT(*) FROM dbo.ListItems WHERE ListId = @listId AND FilmId = @filmId;", connection, transaction))
                {
                    dup.Parameters.Add(DbHelper.P("@listId", SqlDbType.Int, listId));
                    dup.Parameters.Add(DbHelper.P("@filmId", SqlDbType.Int, filmId));
                    if (Convert.ToInt32(await dup.ExecuteScalarAsync()) > 0)
                    {
                        await transaction.RollbackAsync();
                        return "duplicate";
                    }
                }

                await using (var ins = new SqlCommand(@"
INSERT INTO dbo.ListItems (ListId, FilmId, Position)
VALUES (@listId, @filmId, (SELECT ISNULL(MAX(Position), 0) + 1 FROM dbo.ListItems WHERE ListId = @listId));", connection, transaction))
                {
                    ins.Parameters.Add(DbHelper.P("@listId", SqlDbType.Int, listId));
                    ins.Parameters.Add(DbHelper.P("@filmId", SqlDbType.Int, filmId));
                    await ins.ExecuteNonQueryAsync();
                }

                await transaction.CommitAsync();
                return "ok";
            }
            catch
            {
                await transaction.RollbackAsync();
                throw;
            }
        }

        /// <summary>Listeden film çıkarır; liste sahibine ait değilse 0 satır etkilenir (JOIN ile sahiplik kontrolü).</summary>
        public Task<int> RemoveItemAsync(int userId, int listId, int filmId)
        {
            return _db.ExecuteAsync(@"
DELETE li
FROM dbo.ListItems li
INNER JOIN dbo.UserLists ul ON ul.ListId = li.ListId
WHERE li.ListId = @listId AND li.FilmId = @filmId AND ul.UserId = @userId;",
                DbHelper.P("@listId", SqlDbType.Int, listId),
                DbHelper.P("@filmId", SqlDbType.Int, filmId),
                DbHelper.P("@userId", SqlDbType.Int, userId));
        }
    }
}
