using System.Data;
using Cinechive.Data;
using Microsoft.Data.SqlClient;

namespace Cinechive.Services
{
    /// <summary>
    /// Uygulama açılışında çalışır: roller yoksa ekler; hiç Admin yoksa uygulamanın KENDİ
    /// PasswordHasher'ı ile "elif.sezgin / Elif123!" hesabını oluşturur. 02_seed.sql zaten çalıştırıldıysa
    /// hiçbir şey yapmaz. Veri tabanı henüz kurulmadıysa uygulamayı durdurmaz, uyarı yazar.
    /// </summary>
    public class DataSeeder
    {
        private readonly DbHelper _db;
        private readonly UserRepository _users;
        private readonly PasswordHasher _hasher;
        private readonly ILogger<DataSeeder> _logger;

        public DataSeeder(DbHelper db, UserRepository users, PasswordHasher hasher, ILogger<DataSeeder> logger)
        {
            _db = db;
            _users = users;
            _hasher = hasher;
            _logger = logger;
        }

        public async Task SeedAsync()
        {
            try
            {
                // Rol yoksa ekle (IF NOT EXISTS ile tekrar çalıştırılabilir)
                await _db.ExecuteAsync(@"
IF NOT EXISTS (SELECT 1 FROM dbo.Roles WHERE RoleName = N'Admin') INSERT INTO dbo.Roles (RoleName) VALUES (N'Admin');
IF NOT EXISTS (SELECT 1 FROM dbo.Roles WHERE RoleName = N'User')  INSERT INTO dbo.Roles (RoleName) VALUES (N'User');");

                if (!await _users.AnyAdminExistsAsync())
                {
                    if (await _users.UsernameExistsAsync("elif.sezgin"))
                    {
                        // "elif.sezgin" kullanıcı adı alınmış ama admin rolünde değil: rolünü yükselt
                        await _db.ExecuteAsync(@"
UPDATE dbo.Users SET RoleId = (SELECT RoleId FROM dbo.Roles WHERE RoleName = N'Admin'), IsActive = 1
WHERE Username = @u;", DbHelper.P("@u", SqlDbType.NVarChar, "elif.sezgin", 30));
                    }
                    else
                    {
                        var (hash, salt) = _hasher.HashPassword("Elif123!");
                        await _users.CreateAsync("elif.sezgin", "elif.sezgin@cinechive.local", "Elif Sezgin", hash, salt, "Admin");
                    }
                    _logger.LogInformation("DataSeeder: varsayılan admin hesabı hazırlandı (elif.sezgin / Elif123!).");
                }
            }
            catch (SqlException ex)
            {
                _logger.LogWarning("DataSeeder çalışamadı. Veri tabanı kurulmamış olabilir: önce Database/00_full_setup.sql scriptini çalıştırın. (SQL hata no: {Number})", ex.Number);
            }
        }
    }
}
