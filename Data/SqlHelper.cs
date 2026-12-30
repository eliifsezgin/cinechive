using Microsoft.Data.SqlClient;

namespace Cinechive.Data
{
    /// <summary>LIKE kaçışı, SqlException mesaj çevirisi ve SqlDataReader okuma yardımcıları.</summary>
    public static class SqlHelper
    {
        /// <summary>
        /// Kullanıcı arama metnini LIKE deseni olarak hazırlar. Değer C#'ta birleştirilir ve
        /// PARAMETRE olarak gönderilir; SQL metnine eklenmez. %, _ ve [ karakterleri
        /// köşeli parantezle kaçırılarak joker karakter olarak yorumlanmaları engellenir.
        /// Boş arama için null döner (SQL tarafında "@q IS NULL" filtresi devre dışı kalır).
        /// </summary>
        public static string? ContainsPattern(string? text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return null;
            }
            string escaped = text.Trim()
                .Replace("[", "[[]")
                .Replace("%", "[%]")
                .Replace("_", "[_]");
            return "%" + escaped + "%";
        }

        /// <summary>
        /// Aramada Türkçe harf ve aksan farkını yok eder: küçük harf, ı/İ → i, ç → c, ş → s, é → e …
        /// SQL tarafındaki <see cref="FoldSql"/> ile aynı sonucu üretir; böylece "sapik" → "Sapık" bulunur.
        /// </summary>
        public static string Fold(string? text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return string.Empty;
            }
            var sb = new System.Text.StringBuilder(text.Length);
            string decomposed = text.Trim().Replace('ı', 'i').Replace('İ', 'i').Normalize(System.Text.NormalizationForm.FormD);
            foreach (char ch in decomposed)
            {
                if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(ch) != System.Globalization.UnicodeCategory.NonSpacingMark)
                {
                    sb.Append(char.ToLowerInvariant(ch));
                }
            }
            return sb.ToString().Normalize(System.Text.NormalizationForm.FormC);
        }

        /// <summary>
        /// Bir SÜTUN ifadesini (sabit, kod içinde yazılmış; kullanıcı değeri DEĞİL) aramaya uygun hale getiren SQL.
        /// TRANSLATE Türkçe harfleri sadeleştirir, Latin1_General_CI_AI harmanlaması da kalan aksanları (é, à …) eşitler.
        /// </summary>
        public static string FoldSql(string columnExpression) =>
            "LOWER(TRANSLATE((" + columnExpression + ") COLLATE Latin1_General_CI_AI, N'çğıöşüâîûÇĞİÖŞÜÂÎÛ', N'cgiosuaiuCGIOSUAIU'))";

        /// <summary>Sadeleştirilmiş "içerir" deseni (%metin%); boş arama için null.</summary>
        public static string? FoldedContainsPattern(string? text) => ContainsPattern(Fold(text));

        /// <summary>Sadeleştirilmiş "ile başlar" deseni (metin%).</summary>
        public static string? FoldedPrefixPattern(string? text)
        {
            string? contains = FoldedContainsPattern(text);
            return contains?.Substring(1);
        }

        /// <summary>Arama metnini en fazla <paramref name="max"/> farklı kelimeye böler (sadeleştirilmiş, her biri en fazla 40 karakter).</summary>
        public static List<string> SearchTokens(string? text, int max = 5)
        {
            return Fold(text)
                .Split(new[] { ' ', '\t', ',', ';', '"', '\'', '·', '-', ':', '!', '?', '.', '(', ')' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(t => t.Length > 40 ? t[..40] : t)
                .Distinct()
                .Take(max)
                .ToList();
        }

        /// <summary>
        /// SqlException'ı kullanıcıya gösterilebilecek Türkçe mesaja çevirir.
        /// Teknik ayrıntı (tablo/constraint adı) kullanıcıya gösterilmez.
        /// </summary>
        public static string ToUserMessage(SqlException ex)
        {
            return ex.Number switch
            {
                2627 or 2601 => "Bu kayıt zaten mevcut. Aynı bilgilerle ikinci kez eklenemez.",
                547 => "İşlem ilişkili kayıtlar nedeniyle tamamlanamadı (kayıt başka verilerde kullanılıyor ya da geçersiz bir değer içeriyor).",
                -2 => "Veri tabanı zaman aşımına uğradı. Lütfen tekrar deneyin.",
                _ => "Veri tabanı işlemi sırasında beklenmeyen bir hata oluştu."
            };
        }

        public static bool IsDuplicate(SqlException ex) => ex.Number == 2627 || ex.Number == 2601;

        // ---------- SqlDataReader okuma uzantıları (IsDBNull kontrollü) ----------

        public static string GetStr(this SqlDataReader r, string column)
        {
            int i = r.GetOrdinal(column);
            return r.IsDBNull(i) ? string.Empty : r.GetString(i);
        }

        public static string? GetStrOrNull(this SqlDataReader r, string column)
        {
            int i = r.GetOrdinal(column);
            return r.IsDBNull(i) ? null : r.GetString(i);
        }

        public static int GetInt(this SqlDataReader r, string column)
        {
            int i = r.GetOrdinal(column);
            return r.IsDBNull(i) ? 0 : Convert.ToInt32(r.GetValue(i));
        }

        public static int? GetIntOrNull(this SqlDataReader r, string column)
        {
            int i = r.GetOrdinal(column);
            return r.IsDBNull(i) ? null : Convert.ToInt32(r.GetValue(i));
        }

        public static decimal GetDec(this SqlDataReader r, string column)
        {
            int i = r.GetOrdinal(column);
            return r.IsDBNull(i) ? 0m : Convert.ToDecimal(r.GetValue(i));
        }

        public static decimal? GetDecOrNull(this SqlDataReader r, string column)
        {
            int i = r.GetOrdinal(column);
            return r.IsDBNull(i) ? null : Convert.ToDecimal(r.GetValue(i));
        }

        public static bool GetBool(this SqlDataReader r, string column)
        {
            int i = r.GetOrdinal(column);
            return !r.IsDBNull(i) && r.GetBoolean(i);
        }

        public static DateTime GetDate(this SqlDataReader r, string column)
        {
            int i = r.GetOrdinal(column);
            return r.IsDBNull(i) ? DateTime.MinValue : r.GetDateTime(i);
        }

        public static DateTime? GetDateOrNull(this SqlDataReader r, string column)
        {
            int i = r.GetOrdinal(column);
            return r.IsDBNull(i) ? null : r.GetDateTime(i);
        }

        public static byte[] GetBytes(this SqlDataReader r, string column)
        {
            int i = r.GetOrdinal(column);
            return r.IsDBNull(i) ? Array.Empty<byte>() : (byte[])r.GetValue(i);
        }
    }
}
