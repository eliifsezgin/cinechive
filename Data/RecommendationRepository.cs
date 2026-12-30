using System.Data;
using System.Globalization;
using Cinechive.ViewModels;

namespace Cinechive.Data
{
    /// <summary>
    /// "Bu akşam ne izlesem?" önerileri. Filtreler (süre, yıl, tür, izleme durumu) SQL'de parametreyle uygulanır;
    /// adaylar şu puana göre sıralanır:
    ///   site ortalaması (log yoksa 3.0)
    /// + izleneceklerdeyse 1.0
    /// + kullanıcının en çok izlediği 3 türden her biri için 0.3
    /// + 0 - 0.5 arası rastgele pay (her seferinde aynı film çıkmasın diye).
    /// </summary>
    public class RecommendationRepository
    {
        private readonly DbHelper _db;

        public RecommendationRepository(DbHelper db)
        {
            _db = db;
        }

        public Task<List<TonightCandidate>> GetCandidatesAsync(TonightCriteria c, int count)
        {
            const string sql = @"
WITH Fav AS (
    -- Kullanıcının en çok izlediği 3 tür (giriş yapılmamışsa boş)
    SELECT TOP (3) fg.GenreId
    FROM dbo.DiaryLogs l
    INNER JOIN dbo.FilmGenres fg ON fg.FilmId = l.FilmId
    WHERE l.UserId = @userId
    GROUP BY fg.GenreId
    ORDER BY COUNT(*) DESC, AVG(l.Rating) DESC
),
Cand AS (
    SELECT f.FilmId, f.Title, f.OriginalTitle, f.ReleaseYear, f.DurationMinutes, f.Synopsis, f.PosterUrl,
           d.FullName AS DirectorName,
           (SELECT STRING_AGG(g.GenreName, ', ') FROM dbo.FilmGenres fg
              INNER JOIN dbo.Genres g ON g.GenreId = fg.GenreId WHERE fg.FilmId = f.FilmId) AS GenreNames,
           (SELECT AVG(CAST(l.Rating AS DECIMAL(4,2))) FROM dbo.DiaryLogs l WHERE l.FilmId = f.FilmId) AS AvgRating,
           (SELECT COUNT(*) FROM dbo.DiaryLogs l WHERE l.FilmId = f.FilmId) AS LogCount,
           CASE WHEN EXISTS (SELECT 1 FROM dbo.Watchlist w WHERE w.UserId = @userId AND w.FilmId = f.FilmId) THEN 1 ELSE 0 END AS InWatchlist,
           CASE WHEN EXISTS (SELECT 1 FROM dbo.DiaryLogs l WHERE l.UserId = @userId AND l.FilmId = f.FilmId) THEN 1 ELSE 0 END AS Watched,
           (SELECT COUNT(*) FROM dbo.FilmGenres fg WHERE fg.FilmId = f.FilmId AND fg.GenreId IN (SELECT GenreId FROM Fav)) AS FavGenreHits
    FROM dbo.Films f
    INNER JOIN dbo.Directors d ON d.DirectorId = f.DirectorId
    WHERE f.DurationMinutes BETWEEN @minDur AND @maxDur
      AND f.ReleaseYear BETWEEN @minYear AND @maxYear
      AND (@genres IS NULL OR EXISTS (
            SELECT 1 FROM dbo.FilmGenres fg
            WHERE fg.FilmId = f.FilmId
              AND fg.GenreId IN (SELECT TRY_CAST(value AS INT) FROM STRING_SPLIT(@genres, ','))))
      AND (@skip IS NULL OR f.FilmId NOT IN (SELECT TRY_CAST(value AS INT) FROM STRING_SPLIT(@skip, ',')
                                             WHERE TRY_CAST(value AS INT) IS NOT NULL))
)
SELECT TOP (@count) *,
       ISNULL(AvgRating, 3.0) + InWatchlist * 1.0 + FavGenreHits * 0.3
       + (ABS(CHECKSUM(NEWID())) % 100) / 200.0 AS Score
FROM Cand
WHERE (@onlyWatchlist = 0 OR InWatchlist = 1)
  AND (@includeWatched = 1 OR Watched = 0)
ORDER BY Score DESC;";
            return _db.QueryAsync(sql, r => new TonightCandidate
            {
                FilmId = r.GetInt("FilmId"),
                Title = r.GetStr("Title"),
                OriginalTitle = r.GetStrOrNull("OriginalTitle"),
                ReleaseYear = r.GetInt("ReleaseYear"),
                DurationMinutes = r.GetInt("DurationMinutes"),
                Synopsis = r.GetStrOrNull("Synopsis"),
                PosterUrl = r.GetStrOrNull("PosterUrl"),
                DirectorName = r.GetStr("DirectorName"),
                GenreNames = r.GetStrOrNull("GenreNames"),
                AvgRating = r.GetDecOrNull("AvgRating"),
                LogCount = r.GetInt("LogCount"),
                InWatchlist = r.GetInt("InWatchlist") == 1,
                Watched = r.GetInt("Watched") == 1,
                FavGenreHits = r.GetInt("FavGenreHits")
            },
            DbHelper.P("@userId", SqlDbType.Int, c.UserId),
            DbHelper.P("@minDur", SqlDbType.SmallInt, c.MinDuration),
            DbHelper.P("@maxDur", SqlDbType.SmallInt, c.MaxDuration),
            DbHelper.P("@minYear", SqlDbType.SmallInt, c.MinYear),
            DbHelper.P("@maxYear", SqlDbType.SmallInt, c.MaxYear),
            // Liste değerleri yalnızca int'lerden üretilir; SQL'e metin olarak eklenmez, parametreyle gider
            DbHelper.P("@genres", SqlDbType.VarChar, IdList(c.GenreIds), 400),
            DbHelper.P("@skip", SqlDbType.VarChar, IdList(c.Skip), 400),
            DbHelper.P("@onlyWatchlist", SqlDbType.Bit, c.OnlyWatchlist),
            DbHelper.P("@includeWatched", SqlDbType.Bit, c.IncludeWatched || c.UserId == null),
            DbHelper.P("@count", SqlDbType.Int, count));
        }

        /// <summary>Kullanıcının en çok izlediği 3 türün adı ("Neden bu film?" açıklaması için).</summary>
        public Task<List<string>> GetFavoriteGenresAsync(int userId)
        {
            return _db.QueryAsync(@"
SELECT TOP (3) g.GenreName
FROM dbo.DiaryLogs l
INNER JOIN dbo.FilmGenres fg ON fg.FilmId = l.FilmId
INNER JOIN dbo.Genres g ON g.GenreId = fg.GenreId
WHERE l.UserId = @userId
GROUP BY g.GenreId, g.GenreName
ORDER BY COUNT(*) DESC, AVG(l.Rating) DESC;",
                r => r.GetStr("GenreName"), DbHelper.P("@userId", SqlDbType.Int, userId));
        }

        private static string? IdList(List<int> ids) =>
            ids.Count == 0 ? null : string.Join(",", ids.Distinct().Take(50).Select(i => i.ToString(CultureInfo.InvariantCulture)));
    }
}
