using System.Globalization;
using Cinechive.Data;
using Cinechive.Services;
using Cinechive.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Cinechive.Controllers
{
    /// <summary>
    /// "Bu akşam ne izlesem?" sihirbazı: birkaç soru → tek öneri + 3 alternatif.
    /// Herkes kullanabilir; giriş yapan kullanıcıda izlenenler elenir, izlenecekler ve sevdiği türler öne çıkar.
    /// Tüm cevaplar sabit sözlüklerle (beyaz liste) eşlenir; serbest metin SQL'e gitmez.
    /// </summary>
    [AllowAnonymous]
    public class TonightController : BaseController
    {
        private readonly RecommendationRepository _recs;
        private readonly GenreRepository _genres;

        public TonightController(RecommendationRepository recs, GenreRepository genres)
        {
            _recs = recs;
            _genres = genres;
        }

        // Ruh hâli → sitedeki tür adları
        private static readonly Dictionary<string, (string Label, string Icon, string[] Genres)> Moods = new(StringComparer.Ordinal)
        {
            ["heyecan"] = ("Heyecan, gerilim", "bi-lightning-charge", new[] { "Gerilim", "Suç", "Aksiyon", "Gizem" }),
            ["dusundur"] = ("Beni düşündürsün", "bi-lightbulb", new[] { "Dram", "Bilim Kurgu", "Tarih", "Biyografi" }),
            ["eglence"] = ("Keyifli, hafif", "bi-emoji-smile", new[] { "Komedi", "Animasyon", "Macera", "Fantastik", "Müzikal" }),
            ["karanlik"] = ("Karanlık, ürkütücü", "bi-moon-stars", new[] { "Korku", "Gerilim", "Gizem" }),
            ["epik"] = ("Destansı bir şey", "bi-shield", new[] { "Savaş", "Tarih", "Western", "Macera", "Bilim Kurgu" })
        };

        private static readonly Dictionary<string, (string Label, string Icon, int Min, int Max)> Lengths = new(StringComparer.Ordinal)
        {
            ["kisa"] = ("Kısa (≤ 110 dk)", "bi-hourglass-top", 1, 110),
            ["orta"] = ("Orta (111-150 dk)", "bi-hourglass-split", 111, 150),
            ["uzun"] = ("Uzun gece (150+ dk)", "bi-hourglass-bottom", 151, 600)
        };

        private static readonly Dictionary<string, (string Label, string Icon, int Min, int Max)> Eras = new(StringComparer.Ordinal)
        {
            ["klasik"] = ("Klasik (1979 ve öncesi)", "bi-film", 1888, 1979),
            ["modern"] = ("1980 - 2009", "bi-disc", 1980, 2009),
            ["yeni"] = ("Yeni (2010+)", "bi-stars", 2010, 2100)
        };

        private static readonly Dictionary<string, (string Label, string Icon)> Sources = new(StringComparer.Ordinal)
        {
            ["yeni"] = ("İzlemediklerimden", "bi-eye-slash"),
            ["liste"] = ("İzleneceklerimden", "bi-clock-history"),
            ["hepsi"] = ("Tekrar izleyebilirim", "bi-arrow-repeat")
        };

        public async Task<IActionResult> Index([FromQuery] TonightInput input)
        {
            bool isAuth = User.Identity?.IsAuthenticated == true;
            // Beyaz liste dışındaki değerler "fark etmez" (null) olur
            input.Mood = input.Mood != null && Moods.ContainsKey(input.Mood) ? input.Mood : null;
            input.Length = input.Length != null && Lengths.ContainsKey(input.Length) ? input.Length : null;
            input.Era = input.Era != null && Eras.ContainsKey(input.Era) ? input.Era : null;
            input.Source = isAuth && input.Source != null && Sources.ContainsKey(input.Source) ? input.Source : (isAuth ? "yeni" : null);
            var skip = ParseIds(input.Skip);
            input.Skip = skip.Count == 0 ? null : string.Join(",", skip.Select(i => i.ToString(CultureInfo.InvariantCulture)));

            var vm = new TonightViewModel
            {
                Input = input,
                IsAuthenticated = isAuth,
                Moods = Moods.Select(m => new TonightOption(m.Key, m.Value.Label, m.Value.Icon)).ToList(),
                Lengths = Lengths.Select(m => new TonightOption(m.Key, m.Value.Label, m.Value.Icon)).ToList(),
                Eras = Eras.Select(m => new TonightOption(m.Key, m.Value.Label, m.Value.Icon)).ToList(),
                Sources = Sources.Select(m => new TonightOption(m.Key, m.Value.Label, m.Value.Icon)).ToList()
            };
            if (!input.Go)
            {
                return View(vm);
            }

            var criteria = new TonightCriteria
            {
                UserId = isAuth ? CurrentUserId : null,
                OnlyWatchlist = input.Source == "liste",
                IncludeWatched = input.Source == "hepsi",
                Skip = skip
            };
            if (input.Length != null)
            {
                (criteria.MinDuration, criteria.MaxDuration) = (Lengths[input.Length].Min, Lengths[input.Length].Max);
            }
            if (input.Era != null)
            {
                (criteria.MinYear, criteria.MaxYear) = (Eras[input.Era].Min, Eras[input.Era].Max);
            }
            if (input.Mood != null)
            {
                var wanted = Moods[input.Mood].Genres.Select(TmdbClient.NormalizeTitle).ToHashSet();
                criteria.GenreIds = (await _genres.GetAllAsync())
                    .Where(g => wanted.Contains(TmdbClient.NormalizeTitle(g.GenreName)))
                    .Select(g => g.GenreId).ToList();
            }

            var candidates = await _recs.GetCandidatesAsync(criteria, 4);
            if (isAuth)
            {
                vm.FavoriteGenres = await _recs.GetFavoriteGenresAsync(CurrentUserId);
            }
            foreach (var c in candidates)
            {
                c.Reasons = BuildReasons(c, input, vm.FavoriteGenres);
            }
            vm.Pick = candidates.FirstOrDefault();
            vm.Alternatives = candidates.Skip(1).ToList();
            return View(vm);
        }

        /// <summary>"Neden bu film?" maddeleri: yalnızca veri tabanındaki gerçek bilgilere dayanır.</summary>
        private static List<string> BuildReasons(TonightCandidate c, TonightInput input, List<string> favorites)
        {
            var reasons = new List<string>();
            if (c.InWatchlist)
            {
                reasons.Add("İzleneceklerin listende bekliyor.");
            }
            var genres = (c.GenreNames ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            var favMatch = genres.Where(g => favorites.Contains(g)).ToList();
            if (favMatch.Count > 0)
            {
                reasons.Add("En çok izlediğin türden: " + string.Join(", ", favMatch) + ".");
            }
            if (c.AvgRating.HasValue && c.LogCount > 0)
            {
                reasons.Add($"Cinechive üyeleri ortalama ★ {UiFormat.Rating(c.AvgRating)} vermiş ({c.LogCount} log).");
            }
            else
            {
                reasons.Add("Sitede henüz kimse loglamadı; ilk yorumu sen yapabilirsin.");
            }
            if (input.Mood != null)
            {
                reasons.Add($"\"{Moods[input.Mood].Label}\" ruh hâline uygun: {c.GenreNames}.");
            }
            if (input.Length != null)
            {
                reasons.Add($"{UiFormat.Duration(c.DurationMinutes)}; süre tercihine uyuyor.");
            }
            if (c.Watched)
            {
                reasons.Add("Daha önce izlemiştin; tekrar izlemeye değer.");
            }
            return reasons;
        }

        private static List<int> ParseIds(string? text)
        {
            var ids = new List<int>();
            if (string.IsNullOrWhiteSpace(text))
            {
                return ids;
            }
            foreach (var part in text.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Take(30))
            {
                if (int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out int id) && id > 0 && !ids.Contains(id))
                {
                    ids.Add(id);
                }
            }
            return ids;
        }
    }
}
