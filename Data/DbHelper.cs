using System.Data;
using Microsoft.Data.SqlClient;

namespace Cinechive.Data
{
    /// <summary>
    /// Tüm ADO.NET erişiminin geçtiği tek yardımcı sınıf.
    /// Connection string IConfiguration (Dependency Injection) üzerinden okunur.
    /// Her metot kendi bağlantısını açar ve "using" ile kapatır.
    /// </summary>
    public class DbHelper
    {
        private readonly string _connectionString;

        public DbHelper(IConfiguration configuration)
        {
            _connectionString = configuration.GetConnectionString("CinechiveDb")
                ?? throw new InvalidOperationException("appsettings.json içinde 'ConnectionStrings:CinechiveDb' bulunamadı.");
        }

        /// <summary>Transaction gerektiren çok adımlı işlemler için açık olmayan yeni bağlantı döndürür.</summary>
        public SqlConnection CreateConnection() => new SqlConnection(_connectionString);

        /// <summary>INSERT / UPDATE / DELETE çalıştırır, etkilenen satır sayısını döndürür.</summary>
        public async Task<int> ExecuteAsync(string sql, params SqlParameter[] parameters)
        {
            await using var connection = CreateConnection();
            await connection.OpenAsync();
            await using var command = new SqlCommand(sql, connection);
            command.Parameters.AddRange(parameters);
            return await command.ExecuteNonQueryAsync();
        }

        /// <summary>Tek değer döndüren sorgular (COUNT, EXISTS, OUTPUT INSERTED.Id ...).</summary>
        public async Task<T?> ScalarAsync<T>(string sql, params SqlParameter[] parameters)
        {
            await using var connection = CreateConnection();
            await connection.OpenAsync();
            await using var command = new SqlCommand(sql, connection);
            command.Parameters.AddRange(parameters);
            object? result = await command.ExecuteScalarAsync();
            if (result == null || result is DBNull)
            {
                return default;
            }
            Type target = Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T);
            return (T)Convert.ChangeType(result, target);
        }

        /// <summary>SELECT sonucunu verilen eşleme fonksiyonuyla listeye çevirir.</summary>
        public async Task<List<T>> QueryAsync<T>(string sql, Func<SqlDataReader, T> map, params SqlParameter[] parameters)
        {
            var list = new List<T>();
            await using var connection = CreateConnection();
            await connection.OpenAsync();
            await using var command = new SqlCommand(sql, connection);
            command.Parameters.AddRange(parameters);
            await using SqlDataReader reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                list.Add(map(reader));
            }
            return list;
        }

        /// <summary>İlk satırı döndürür, yoksa null.</summary>
        public async Task<T?> QueryFirstOrDefaultAsync<T>(string sql, Func<SqlDataReader, T> map, params SqlParameter[] parameters) where T : class
        {
            await using var connection = CreateConnection();
            await connection.OpenAsync();
            await using var command = new SqlCommand(sql, connection);
            command.Parameters.AddRange(parameters);
            await using SqlDataReader reader = await command.ExecuteReaderAsync();
            if (await reader.ReadAsync())
            {
                return map(reader);
            }
            return null;
        }

        /// <summary>
        /// Sayfalama için: aynı komutta önce COUNT(*) sonra OFFSET/FETCH sorgusu çalışır.
        /// İki sonuç kümesi NextResult ile okunur; parametreler bir kez gönderilir.
        /// </summary>
        public async Task<(int Total, List<T> Items)> QueryPagedAsync<T>(string countSql, string pageSql, Func<SqlDataReader, T> map, params SqlParameter[] parameters)
        {
            var items = new List<T>();
            int total = 0;
            await using var connection = CreateConnection();
            await connection.OpenAsync();
            await using var command = new SqlCommand(countSql + ";\n" + pageSql, connection);
            command.Parameters.AddRange(parameters);
            await using SqlDataReader reader = await command.ExecuteReaderAsync();
            if (await reader.ReadAsync())
            {
                total = reader.GetInt32(0);
            }
            await reader.NextResultAsync();
            while (await reader.ReadAsync())
            {
                items.Add(map(reader));
            }
            return (total, items);
        }

        /// <summary>Tipi açıkça belirtilmiş parametre oluşturur. null değer DBNull olarak gönderilir.</summary>
        public static SqlParameter P(string name, SqlDbType type, object? value, int size = 0)
        {
            var parameter = new SqlParameter(name, type);
            if (size > 0)
            {
                parameter.Size = size;
            }
            parameter.Value = value ?? DBNull.Value;
            return parameter;
        }

        /// <summary>DECIMAL parametresi (precision/scale ile).</summary>
        public static SqlParameter Dec(string name, decimal? value, byte precision, byte scale)
        {
            return new SqlParameter(name, SqlDbType.Decimal)
            {
                Precision = precision,
                Scale = scale,
                Value = value.HasValue ? value.Value : DBNull.Value
            };
        }
    }
}
