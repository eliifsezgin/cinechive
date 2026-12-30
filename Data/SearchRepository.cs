using System.Data;
using Microsoft.Data.SqlClient;
using Cinechive.ViewModels;

namespace Cinechive.Data
{
    /// <summary>
    /// Site geneli arama: film, yönetmen, üye ve tür.
    /// - Türkçe harf/aksan duyarsız ("sapik" → Sapık, "amelie" → Amélie).
    /// - Çok kelimeli: her kelime filmin adında, orijinal adında, yönetmeninde, yönetmenin ülkesinde, türünde
    ///   veya yılında geçmeli ("nolan 2010", "kore gerilim").
    /// - Kelimeler en fazla 5 tane; her biri AYRI parametre (@t1..@t5). Kullanılmayanlar NULL gönderilir,
    ///   böylece SQL metni her zaman aynıdır ve kullanıcı metni asla SQL'e eklenmez.
    /// - Sıralama: tam ad eşleşmesi > adın başı > adın içi > yönetmen > diğer; eşitlikte popülerlik.
    /// </summary>
    public class SearchRepository
    {
        private const int MaxTokens = 5;
        private readonly DbHelper _db;

        public SearchRepository(DbHelper db)
        {
            _db = db;
        }

        private static readonly string FT = SqlHelper.FoldSql("f.Title");
        private static readonly string FO = SqlHelper.FoldSql("ISNULL(f.OriginalTitle, N'')");
        private static readonly string FD = SqlHelper.FoldSql("d.FullName");

        // Tüm kelimeler (AND) samanlıkta geçmeli
        private static string TokenWhere(string hay) => string.Join(" AND ",
            Enumerable.Range(1, MaxTokens).Select(i => $"(@t{i} IS NULL OR {hay} LIKE @t{i})"));

        private static IEnumerable<SqlParameter> TokenParams(IReadOnlyList<string> tokens) =>
            Enumerable.Range(1, MaxTokens).Select(i =>
                DbHelper.P($"@t{i}", SqlDbType.NVarChar, i <= tokens.Count ? SqlHelper.ContainsPattern(tokens[i - 1]) : null, 100));

        private static readonly string FilmSql = @"
SELECT TOP (@take) x.FilmId, x.Title, x.OriginalTitle, x.ReleaseYear, x.PosterUrl, x.DirectorName, x.GenreNames,
       s.AvgRating, ISNULL(s.LogCount, 0) AS LogCount
FROM (
    SELECT f.FilmId, f.Title, f.OriginalTitle, f.ReleaseYear, f.PosterUrl, d.FullName AS DirectorName, g.GenreNames,
           " + FT + @" AS FT, " + FO + @" AS FO, " + FD + @" AS FD,
           " + FT + " + N' ' + " + FO + " + N' ' + " + FD + @" + N' ' + CAST(f.ReleaseYear AS NVARCHAR(4)) + N' '
             + " + SqlHelper.FoldSql("ISNULL(g.GenreNames, N'') + N' ' + ISNULL(d.Country, N'')") + @" AS Hay
    FROM dbo.Films f
    INNER JOIN dbo.Directors d ON d.DirectorId = f.DirectorId
    OUTER APPLY (SELECT STRING_AGG(gg.GenreName, N', ') WITHIN GROUP (ORDER BY gg.GenreName) AS GenreNames
                   FROM dbo.FilmGenres fg INNER JOIN dbo.Genres gg ON gg.GenreId = fg.GenreId
                  WHERE fg.FilmId = f.FilmId) g
) x
LEFT JOIN (SELECT FilmId, AVG(CAST(Rating AS DECIMAL(4,2))) AS AvgRating, COUNT(*) AS LogCount
             FROM dbo.DiaryLogs GROUP BY FilmId) s ON s.FilmId = x.FilmId
WHERE " + TokenWhere("x.Hay") + @"
ORDER BY CASE WHEN x.FT = @full OR x.FO = @full THEN 100
              WHEN x.FT LIKE @prefix OR x.FO LIKE @prefix THEN 60
              WHEN x.FT LIKE @contains OR x.FO LIKE @contains THEN 40
              WHEN x.FD LIKE @contains THEN 25
              ELSE 10 END DESC,
         ISNULL(s.LogCount, 0) DESC, x.Title ASC;";

        public Task<List<SearchFilm>> SearchFilmsAsync(string query, IReadOnlyList<string> tokens, int take)
        {
            var ps = new List<SqlParameter>(TokenParams(tokens))
            {
                DbHelper.P("@take", SqlDbType.Int, take),
                DbHelper.P("@full", SqlDbType.NVarChar, SqlHelper.Fold(query), 220),
                DbHelper.P("@prefix", SqlDbType.NVarChar, SqlHelper.FoldedPrefixPattern(query), 220),
                DbHelper.P("@contains", SqlDbType.NVarChar, SqlHelper.FoldedContainsPattern(query), 220)
            };
            return _db.QueryAsync(FilmSql, r => new SearchFilm
            {
                FilmId = r.GetInt("FilmId"),
                Title = r.GetStr("Title"),
                OriginalTitle = r.GetStrOrNull("OriginalTitle"),
                ReleaseYear = r.GetInt("ReleaseYear"),
                PosterUrl = r.GetStrOrNull("PosterUrl"),
                DirectorName = r.GetStr("DirectorName"),
                GenreNames = r.GetStrOrNull("GenreNames"),
                AvgRating = r.GetDecOrNull("AvgRating"),
                LogCount = r.GetInt("LogCount")
            }, ps.ToArray());
        }

        private static readonly string DirectorSql = @"
SELECT TOP (@take) d.DirectorId, d.FullName, d.Country, COUNT(f.FilmId) AS FilmCount
FROM dbo.Directors d
LEFT JOIN dbo.Films f ON f.DirectorId = d.DirectorId
WHERE " + TokenWhere(SqlHelper.FoldSql("d.FullName + N' ' + ISNULL(d.Country, N'')")) + @"
GROUP BY d.DirectorId, d.FullName, d.Country
HAVING COUNT(f.FilmId) > 0
ORDER BY CASE WHEN " + FD + @" LIKE @prefix THEN 1 ELSE 0 END DESC, COUNT(f.FilmId) DESC, d.FullName;";

        public Task<List<SearchDirector>> SearchDirectorsAsync(string query, IReadOnlyList<string> tokens, int take)
        {
            var ps = new List<SqlParameter>(TokenParams(tokens))
            {
                DbHelper.P("@take", SqlDbType.Int, take),
                DbHelper.P("@prefix", SqlDbType.NVarChar, SqlHelper.FoldedPrefixPattern(query), 220)
            };
            return _db.QueryAsync(DirectorSql, r => new SearchDirector
            {
                DirectorId = r.GetInt("DirectorId"),
                FullName = r.GetStr("FullName"),
                Country = r.GetStrOrNull("Country"),
                FilmCount = r.GetInt("FilmCount")
            }, ps.ToArray());
        }

        private static readonly string MemberHay = SqlHelper.FoldSql("u.Username + N' ' + ISNULL(u.FullName, N'')");

        private static readonly string MemberSql = @"
SELECT TOP (@take) u.Username, u.FullName,
       (SELECT COUNT(*) FROM dbo.DiaryLogs l WHERE l.UserId = u.UserId) AS LogCount
FROM dbo.Users u
WHERE u.IsActive = 1 AND " + TokenWhere(MemberHay) + @"
ORDER BY CASE WHEN " + SqlHelper.FoldSql("u.Username") + @" LIKE @prefix THEN 1 ELSE 0 END DESC, LogCount DESC, u.Username;";

        /// <summary>Yalnızca aktif üyeler; e-posta aranmaz ve gösterilmez.</summary>
        public Task<List<SearchMember>> SearchMembersAsync(string query, IReadOnlyList<string> tokens, int take)
        {
            var ps = new List<SqlParameter>(TokenParams(tokens))
            {
                DbHelper.P("@take", SqlDbType.Int, take),
                DbHelper.P("@prefix", SqlDbType.NVarChar, SqlHelper.FoldedPrefixPattern(query), 220)
            };
            return _db.QueryAsync(MemberSql, r => new SearchMember
            {
                Username = r.GetStr("Username"),
                FullName = r.GetStr("FullName"),
                LogCount = r.GetInt("LogCount")
            }, ps.ToArray());
        }

        private static readonly string GenreSql = @"
SELECT TOP (@take) g.GenreId, g.GenreName, COUNT(fg.FilmId) AS FilmCount
FROM dbo.Genres g
LEFT JOIN dbo.FilmGenres fg ON fg.GenreId = g.GenreId
WHERE " + SqlHelper.FoldSql("g.GenreName") + @" LIKE @contains
GROUP BY g.GenreId, g.GenreName
HAVING COUNT(fg.FilmId) > 0
ORDER BY COUNT(fg.FilmId) DESC;";

        /// <summary>Tür adı, aramanın tamamını içeriyorsa ("bilim" → Bilim Kurgu).</summary>
        public Task<List<SearchGenre>> SearchGenresAsync(string query, int take)
        {
            return _db.QueryAsync(GenreSql, r => new SearchGenre
            {
                GenreId = r.GetInt("GenreId"),
                Name = r.GetStr("GenreName"),
                FilmCount = r.GetInt("FilmCount")
            },
                DbHelper.P("@take", SqlDbType.Int, take),
                DbHelper.P("@contains", SqlDbType.NVarChar, SqlHelper.FoldedContainsPattern(query), 220));
        }
    }
}
