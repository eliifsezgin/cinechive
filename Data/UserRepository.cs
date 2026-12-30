using System.Data;
using Cinechive.Models;
using Cinechive.ViewModels;
using Microsoft.Data.SqlClient;

namespace Cinechive.Data
{
    /// <summary>Users ve Roles tablolarına ait tüm SQL işlemleri.</summary>
    public class UserRepository
    {
        private readonly DbHelper _db;

        public UserRepository(DbHelper db)
        {
            _db = db;
        }

        // Kullanıcı + rol adını birlikte okuyan ortak SELECT gövdesi (INNER JOIN)
        private const string SelectUser = @"
SELECT u.UserId, u.Username, u.Email, u.PasswordHash, u.PasswordSalt, u.FullName, u.Bio, u.AvatarUrl,
       u.RoleId, r.RoleName, u.IsActive, u.CreatedAt, u.LastLoginAt,
       (SELECT COUNT(*) FROM dbo.DiaryLogs d WHERE d.UserId = u.UserId) AS LogCount
FROM dbo.Users u
INNER JOIN dbo.Roles r ON r.RoleId = u.RoleId";

        private static User Map(SqlDataReader r) => new User
        {
            UserId = r.GetInt("UserId"),
            Username = r.GetStr("Username"),
            Email = r.GetStr("Email"),
            PasswordHash = r.GetBytes("PasswordHash"),
            PasswordSalt = r.GetBytes("PasswordSalt"),
            FullName = r.GetStr("FullName"),
            Bio = r.GetStrOrNull("Bio"),
            AvatarUrl = r.GetStrOrNull("AvatarUrl"),
            RoleId = r.GetInt("RoleId"),
            RoleName = r.GetStr("RoleName"),
            IsActive = r.GetBool("IsActive"),
            CreatedAt = r.GetDate("CreatedAt"),
            LastLoginAt = r.GetDateOrNull("LastLoginAt"),
            LogCount = r.GetInt("LogCount")
        };

        public Task<User?> GetByIdAsync(int userId)
        {
            // WHERE ile tek kullanıcı
            return _db.QueryFirstOrDefaultAsync(SelectUser + " WHERE u.UserId = @id;", Map,
                DbHelper.P("@id", SqlDbType.Int, userId));
        }

        public Task<User?> GetByUsernameAsync(string username)
        {
            return _db.QueryFirstOrDefaultAsync(SelectUser + " WHERE u.Username = @username;", Map,
                DbHelper.P("@username", SqlDbType.NVarChar, username, 30));
        }

        /// <summary>Giriş: kullanıcı adı VEYA e-posta ile arama.</summary>
        public Task<User?> GetByUsernameOrEmailAsync(string usernameOrEmail)
        {
            return _db.QueryFirstOrDefaultAsync(SelectUser + " WHERE u.Username = @login OR u.Email = @login;", Map,
                DbHelper.P("@login", SqlDbType.NVarChar, usernameOrEmail.Trim(), 100));
        }

        public async Task<bool> UsernameExistsAsync(string username)
        {
            int count = await _db.ScalarAsync<int>("SELECT COUNT(*) FROM dbo.Users WHERE Username = @username;",
                DbHelper.P("@username", SqlDbType.NVarChar, username.Trim(), 30));
            return count > 0;
        }

        /// <summary>E-posta başka bir kullanıcıda var mı? (güncellemede kendisi hariç tutulur)</summary>
        public async Task<bool> EmailExistsAsync(string email, int? excludeUserId = null)
        {
            int count = await _db.ScalarAsync<int>(
                "SELECT COUNT(*) FROM dbo.Users WHERE Email = @email AND (@excludeId IS NULL OR UserId <> @excludeId);",
                DbHelper.P("@email", SqlDbType.NVarChar, email.Trim(), 100),
                DbHelper.P("@excludeId", SqlDbType.Int, excludeUserId));
            return count > 0;
        }

        /// <summary>Yeni kullanıcı ekler (varsayılan 'User' rolü alt sorgu ile bulunur). Yeni UserId döner.</summary>
        public async Task<int> CreateAsync(string username, string email, string fullName, byte[] hash, byte[] salt, string roleName = "User")
        {
            const string sql = @"
INSERT INTO dbo.Users (Username, Email, PasswordHash, PasswordSalt, FullName, RoleId, IsActive)
OUTPUT INSERTED.UserId
VALUES (@username, @email, @hash, @salt, @fullName,
        (SELECT RoleId FROM dbo.Roles WHERE RoleName = @roleName), 1);";
            return await _db.ScalarAsync<int>(sql,
                DbHelper.P("@username", SqlDbType.NVarChar, username.Trim(), 30),
                DbHelper.P("@email", SqlDbType.NVarChar, email.Trim(), 100),
                DbHelper.P("@hash", SqlDbType.VarBinary, hash, 32),
                DbHelper.P("@salt", SqlDbType.VarBinary, salt, 16),
                DbHelper.P("@fullName", SqlDbType.NVarChar, fullName.Trim(), 100),
                DbHelper.P("@roleName", SqlDbType.NVarChar, roleName, 20));
        }

        public Task<int> UpdateLastLoginAsync(int userId)
        {
            return _db.ExecuteAsync("UPDATE dbo.Users SET LastLoginAt = SYSDATETIME() WHERE UserId = @id;",
                DbHelper.P("@id", SqlDbType.Int, userId));
        }

        /// <summary>Kullanıcının kendi profilini güncellemesi. WHERE UserId = oturumdaki kullanıcı.</summary>
        public Task<int> UpdateProfileAsync(int userId, string email, string fullName, string? bio, string? avatarUrl)
        {
            const string sql = @"
UPDATE dbo.Users
SET Email = @email, FullName = @fullName, Bio = @bio, AvatarUrl = @avatarUrl
WHERE UserId = @id;";
            return _db.ExecuteAsync(sql,
                DbHelper.P("@email", SqlDbType.NVarChar, email.Trim(), 100),
                DbHelper.P("@fullName", SqlDbType.NVarChar, fullName.Trim(), 100),
                DbHelper.P("@bio", SqlDbType.NVarChar, string.IsNullOrWhiteSpace(bio) ? null : bio.Trim(), 500),
                DbHelper.P("@avatarUrl", SqlDbType.NVarChar, string.IsNullOrWhiteSpace(avatarUrl) ? null : avatarUrl.Trim(), 300),
                DbHelper.P("@id", SqlDbType.Int, userId));
        }

        public Task<int> UpdatePasswordAsync(int userId, byte[] hash, byte[] salt)
        {
            return _db.ExecuteAsync("UPDATE dbo.Users SET PasswordHash = @hash, PasswordSalt = @salt WHERE UserId = @id;",
                DbHelper.P("@hash", SqlDbType.VarBinary, hash, 32),
                DbHelper.P("@salt", SqlDbType.VarBinary, salt, 16),
                DbHelper.P("@id", SqlDbType.Int, userId));
        }

        /// <summary>
        /// Her istekte çağrılır (cookie OnValidatePrincipal): kullanıcı hâlâ var mı, aktif mi, rolü ne?
        /// Admin hesabı pasifleştirirse veya rolü değişirse mevcut oturum geçersiz sayılır.
        /// </summary>
        public async Task<(bool IsActive, string RoleName)?> GetAuthStateAsync(int userId)
        {
            var list = await _db.QueryAsync(
                "SELECT u.IsActive, r.RoleName FROM dbo.Users u INNER JOIN dbo.Roles r ON r.RoleId = u.RoleId WHERE u.UserId = @id;",
                r => (r.GetBool("IsActive"), r.GetStr("RoleName")),
                DbHelper.P("@id", SqlDbType.Int, userId));
            return list.Count == 0 ? null : list[0];
        }

        public Task<List<Role>> GetRolesAsync()
        {
            return _db.QueryAsync("SELECT RoleId, RoleName FROM dbo.Roles ORDER BY RoleName;",
                r => new Role { RoleId = r.GetInt("RoleId"), RoleName = r.GetStr("RoleName") });
        }

        public async Task<bool> AnyAdminExistsAsync()
        {
            int count = await _db.ScalarAsync<int>(
                "SELECT COUNT(*) FROM dbo.Users u INNER JOIN dbo.Roles r ON r.RoleId = u.RoleId WHERE r.RoleName = N'Admin';");
            return count > 0;
        }

        /// <summary>Belirtilen kullanıcı HARİÇ aktif admin sayısı ("son aktif admin" koruması için).</summary>
        public async Task<int> CountOtherActiveAdminsAsync(int excludeUserId)
        {
            const string sql = @"
SELECT COUNT(*)
FROM dbo.Users u
INNER JOIN dbo.Roles r ON r.RoleId = u.RoleId
WHERE r.RoleName = N'Admin' AND u.IsActive = 1 AND u.UserId <> @id;";
            return await _db.ScalarAsync<int>(sql, DbHelper.P("@id", SqlDbType.Int, excludeUserId));
        }

        // Admin listesinde izin verilen sıralamalar (BEYAZ LİSTE). Kullanıcıdan gelen değer SQL'e eklenmez,
        // yalnızca bu sözlükte karşılığı olan sabit ifade kullanılır.
        private static readonly Dictionary<string, string> UserSorts = new(StringComparer.OrdinalIgnoreCase)
        {
            ["username"] = "u.Username ASC",
            ["username_desc"] = "u.Username DESC",
            ["created"] = "u.CreatedAt ASC",
            ["created_desc"] = "u.CreatedAt DESC",
            ["lastlogin_desc"] = "u.LastLoginAt DESC",
            ["logs_desc"] = "LogCount DESC, u.Username ASC"
        };

        /// <summary>Admin kullanıcı listesi: arama + rol + aktiflik filtresi + sıralama + sayfalama.</summary>
        public async Task<PagedResult<User>> SearchAsync(UserFilter filter)
        {
            int page = PagedResult<User>.NormalizePage(filter.Page);
            string orderBy = UserSorts.TryGetValue(filter.Sort ?? "", out var s) ? s : UserSorts["created_desc"];

            const string where = @"
WHERE (@q IS NULL OR u.Username LIKE @q OR u.Email LIKE @q OR u.FullName LIKE @q)
  AND (@roleId IS NULL OR u.RoleId = @roleId)
  AND (@isActive IS NULL OR u.IsActive = @isActive)";

            string countSql = "SELECT COUNT(*) FROM dbo.Users u " + where;
            string pageSql = SelectUser + where + " ORDER BY " + orderBy +
                             " OFFSET @offset ROWS FETCH NEXT @pageSize ROWS ONLY;";

            var (total, items) = await _db.QueryPagedAsync(countSql, pageSql, Map,
                DbHelper.P("@q", SqlDbType.NVarChar, SqlHelper.ContainsPattern(filter.Q), 120),
                DbHelper.P("@roleId", SqlDbType.Int, filter.RoleId),
                DbHelper.P("@isActive", SqlDbType.Bit, filter.IsActive),
                DbHelper.P("@offset", SqlDbType.Int, (page - 1) * filter.PageSize),
                DbHelper.P("@pageSize", SqlDbType.Int, filter.PageSize));

            return new PagedResult<User>(items, total, page, filter.PageSize);
        }

        /// <summary>Admin'in kullanıcı bilgisi, rolü ve aktifliğini güncellemesi.</summary>
        public Task<int> UpdateByAdminAsync(int userId, string email, string fullName, string? bio, int roleId, bool isActive)
        {
            const string sql = @"
UPDATE dbo.Users
SET Email = @email, FullName = @fullName, Bio = @bio, RoleId = @roleId, IsActive = @isActive
WHERE UserId = @id;";
            return _db.ExecuteAsync(sql,
                DbHelper.P("@email", SqlDbType.NVarChar, email.Trim(), 100),
                DbHelper.P("@fullName", SqlDbType.NVarChar, fullName.Trim(), 100),
                DbHelper.P("@bio", SqlDbType.NVarChar, string.IsNullOrWhiteSpace(bio) ? null : bio.Trim(), 500),
                DbHelper.P("@roleId", SqlDbType.Int, roleId),
                DbHelper.P("@isActive", SqlDbType.Bit, isActive),
                DbHelper.P("@id", SqlDbType.Int, userId));
        }

        public Task<int> SetActiveAsync(int userId, bool isActive)
        {
            return _db.ExecuteAsync("UPDATE dbo.Users SET IsActive = @isActive WHERE UserId = @id;",
                DbHelper.P("@isActive", SqlDbType.Bit, isActive),
                DbHelper.P("@id", SqlDbType.Int, userId));
        }

        public Task<int> SetRoleAsync(int userId, int roleId)
        {
            return _db.ExecuteAsync("UPDATE dbo.Users SET RoleId = @roleId WHERE UserId = @id;",
                DbHelper.P("@roleId", SqlDbType.Int, roleId),
                DbHelper.P("@id", SqlDbType.Int, userId));
        }

        /// <summary>
        /// Kullanıcıyı siler. Log/watchlist/beğeni/listeleri ON DELETE CASCADE ile silinir.
        /// Sosyal tablolar (takip, log beğenisi, yorum) Users'a CASCADE olmadan bağlı olduğu için
        /// önce aynı transaction içinde elle silinir; bir adım hata verirse hiçbir şey silinmez.
        /// </summary>
        public async Task<int> DeleteAsync(int userId)
        {
            await using var connection = _db.CreateConnection();
            await connection.OpenAsync();
            await using SqlTransaction transaction = (SqlTransaction)await connection.BeginTransactionAsync();
            try
            {
                const string sql = @"
DELETE FROM dbo.Notifications WHERE UserId = @id OR ActorId = @id;
DELETE FROM dbo.WatchParties WHERE HostId = @id;
DELETE FROM dbo.PartyVotes   WHERE UserId = @id;
UPDATE dbo.PartyFilms SET AddedBy = NULL WHERE AddedBy = @id;
DELETE FROM dbo.PartyMembers WHERE UserId = @id;
DELETE FROM dbo.UserFollows WHERE FollowerId = @id OR FolloweeId = @id;
DELETE FROM dbo.LogLikes    WHERE UserId = @id;
DELETE FROM dbo.LogComments WHERE UserId = @id;
DELETE FROM dbo.Users       WHERE UserId = @id;
SELECT @@ROWCOUNT;";
                await using var command = new SqlCommand(sql, connection, transaction);
                command.Parameters.Add(DbHelper.P("@id", SqlDbType.Int, userId));
                int affected = Convert.ToInt32(await command.ExecuteScalarAsync());
                await transaction.CommitAsync();
                return affected;
            }
            catch
            {
                await transaction.RollbackAsync();
                throw;
            }
        }
    }
}
