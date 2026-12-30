using Cinechive.Data;
using Cinechive.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Cinechive.Controllers
{
    /// <summary>"İstatistiklerim": yıllık özet, aylık grafik, en çok izlenen tür/yönetmen, yıllık hedef ve rozetler.</summary>
    [Authorize]
    public class StatsController : BaseController
    {
        private readonly InsightRepository _insights;

        private readonly StatsRepository _stats;

        public StatsController(InsightRepository insights, StatsRepository stats)
        {
            _stats = stats;
            _insights = insights;
        }

        public async Task<IActionResult> Index(int? year)
        {
            int current = DateTime.Today.Year;
            // Yıl yalnızca makul aralıkta kabul edilir; aksi hâlde bu yıl gösterilir
            int y = year is >= 1900 and <= 2100 ? year.Value : current;
            var vm = await BuildAsync(y);
            vm.Goal.TargetCount = vm.GoalTarget;
            return View(vm);
        }

        /// <summary>
        /// Etkileşimli grafiklerin verisi (JSON): ay ay log/saat/ortalama puan, bir önceki yılın aylık logları,
        /// puan dağılımı ve türler. Yalnızca giriş yapan kullanıcının kendi verisi.
        /// </summary>
        [HttpGet]
        public async Task<IActionResult> Chart(int? year)
        {
            int y = year is >= 1900 and <= 2100 ? year.Value : DateTime.Today.Year;
            int userId = CurrentUserId;
            var months = await _insights.GetMonthlyDetailAsync(userId, y);
            var prev = await _insights.GetMonthlyDetailAsync(userId, y - 1);
            var dist = await _insights.GetRatingDistributionAsync(userId, y);
            var genres = await _insights.GetTopGenresAsync(userId, y, 8);
            return Json(new
            {
                year = y,
                months = months.Select(m => new { logs = m.Logs, hours = Math.Round(m.Minutes / 60.0, 1), avg = m.AvgRating }),
                prev = prev.Any(m => m.Logs > 0) ? prev.Select(m => m.Logs) : null,
                ratings = dist.OrderBy(kv => kv.Key).Select(kv => new { r = kv.Key, c = kv.Value }),
                genres = genres.Select(g => new { id = g.Id, name = g.Name, c = g.Count, avg = g.AvgRating })
            });
        }

        // Puan yalnızca yarım yıldız adımlarıyla (0,5 … 5) kabul edilir
        private static readonly HashSet<decimal> AllowedRatings = Enumerable.Range(1, 10).Select(i => i / 2m).ToHashSet();

        /// <summary>Grafikte tıklanan dilimin (ay / puan / tür) filmleri. Geçersiz filtre 400 döner.</summary>
        [HttpGet]
        public async Task<IActionResult> Slice(int? year, int? month, decimal? rating, int? genreId)
        {
            int y = year is >= 1900 and <= 2100 ? year.Value : DateTime.Today.Year;
            if ((month.HasValue && month is < 1 or > 12) || (rating.HasValue && !AllowedRatings.Contains(rating.Value)) || genreId is <= 0)
            {
                return BadRequest();
            }
            if (!month.HasValue && !rating.HasValue && !genreId.HasValue)
            {
                return BadRequest();
            }
            var logs = await _insights.GetLogsForSliceAsync(CurrentUserId, y, month, rating, genreId);
            return Json(logs.Select(l => new
            {
                url = Url.Action("Details", "Films", new { id = l.FilmId }),
                title = l.Title,
                year = l.ReleaseYear,
                date = Cinechive.Services.UiFormat.Date(l.WatchedDate),
                rating = Cinechive.Services.UiFormat.Rating(l.Rating),
                poster = Cinechive.Services.UiFormat.SafePosterUrl(l.PosterUrl)
            }));
        }

        /// <summary>Yıl sonu "Cinechive Özetim": hikâye boyutunda (1080×1920) paylaşılabilir kartlar.</summary>
        public async Task<IActionResult> Wrapped(int? year)
        {
            int y = year is >= 1900 and <= 2100 ? year.Value : DateTime.Today.Year;
            var data = await BuildAsync(y);
            var vm = new WrappedViewModel
            {
                Data = data,
                Username = Cinechive.Services.ClaimsPrincipalExtensions.GetUsername(User)
            };
            string topGenre = data.TopGenres.FirstOrDefault()?.Name ?? string.Empty;
            (vm.PersonaName, vm.PersonaText) = Personas.TryGetValue(Cinechive.Services.TmdbClient.NormalizeTitle(topGenre), out var p)
                ? p
                : ("Sinema Gezgini", "Her türden biraz; senin için iyi film iyi filmdir.");
            decimal avg = data.Summary.AvgRating ?? 0;
            (vm.RaterStyle, vm.RaterText) = avg >= 4.2m ? ("Cömert puanlayıcı", "Yıldızları esirgemiyorsun.")
                : avg > 0 && avg <= 3.2m ? ("Titiz eleştirmen", "Senden 5 yıldız almak kolay değil.")
                : ("Dengeli göz", "Ne fazla cömert ne fazla sert.");
            return View(vm);
        }

        /// <summary>En çok izlenen türe göre eğlenceli "sinema kişiliği" (sabit sözlük; anahtarlar normalleştirilmiş tür adı).</summary>
        private static readonly Dictionary<string, (string, string)> Personas = new[]
        {
            ("Suç", "Karanlık Sokakların Dedektifi", "Soygunlar, mafya, ipuçları… Senin için iyi film bir sırrı olan filmdir."),
            ("Dram", "Duygu Avcısı", "Karakterlerin iç dünyası seni her şeyden çok etkiliyor."),
            ("Bilim Kurgu", "Zaman Yolcusu", "Uzay, gelecek ve 'ya şöyle olsaydı?' soruları senin alanın."),
            ("Gerilim", "Gerilim Bağımlısı", "Kalp atışın hızlanmıyorsa film sayılmaz."),
            ("Aksiyon", "Adrenalin Tutkunu", "Kovalamaca, patlama, kahraman: tamam, başlayalım."),
            ("Macera", "Kâşif Ruh", "Haritada olmayan yerlere gitmeyi seviyorsun."),
            ("Animasyon", "Çizgi Büyüsü Âşığı", "Her karesi elle çizilmiş dünyalara kalbini kaptırdın."),
            ("Fantastik", "Masal Gezgini", "Ejderhalar, büyüler, başka diyarlar… gerçekçilik fazla sıkıcı."),
            ("Korku", "Karanlıktan Korkmayan", "Işıklar sönünce sen keyiflenirsin."),
            ("Komedi", "Kahkaha Koleksiyoncusu", "İyi bir film seni güldüren filmdir."),
            ("Savaş", "Cephe Muhabiri", "Tarihin en zor anlarına tanıklık etmekten çekinmiyorsun."),
            ("Gizem", "Bulmaca Çözücü", "Sonu tahmin etmeye çalışmadan film izleyemiyorsun."),
            ("Tarih", "Zaman Arkeoloğu", "Geçmişi beyaz perdede yeniden yaşamayı seviyorsun."),
            ("Biyografi", "Hayat Hikâyesi Meraklısı", "Gerçek insanların gerçek hikâyeleri seni büyülüyor."),
            ("Western", "Vahşi Batı Kovboyu", "Toz, güneş ve düello: klasiklerin klasiği."),
            ("Müzikal", "Ritim Ruhu", "Şarkıyla anlatılan hikâye iki kat güzel.")
        }.ToDictionary(x => Cinechive.Services.TmdbClient.NormalizeTitle(x.Item1), x => (x.Item2, x.Item3));

        /// <summary>Bu yılın hedefini kaydeder (yalnızca içinde bulunulan yıl için).</summary>
        [HttpPost]
        public async Task<IActionResult> SetGoal([Bind(Prefix = "Goal")] GoalInput input)
        {
            int current = DateTime.Today.Year;
            if (!ModelState.IsValid)
            {
                var vm = await BuildAsync(current);
                vm.Goal = input;
                return View(nameof(Index), vm);
            }
            await _insights.SetGoalAsync(CurrentUserId, current, input.TargetCount!.Value);
            Success($"{current} hedefin {input.TargetCount} film olarak kaydedildi.");
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        public async Task<IActionResult> DeleteGoal()
        {
            int current = DateTime.Today.Year;
            if (await _insights.DeleteGoalAsync(CurrentUserId, current) > 0)
            {
                Success($"{current} hedefin kaldırıldı.");
            }
            else
            {
                Error("Kaldırılacak bir hedef bulunamadı.");
            }
            return RedirectToAction(nameof(Index));
        }

        private async Task<InsightsViewModel> BuildAsync(int year)
        {
            int userId = CurrentUserId;
            int current = DateTime.Today.Year;
            var years = await _insights.GetYearsAsync(userId);
            if (!years.Contains(current))
            {
                years.Insert(0, current);
            }
            if (!years.Contains(year))
            {
                years.Add(year);
                years.Sort((a, b) => b.CompareTo(a));
            }
            var highlights = await _insights.GetHighlightsAsync(userId, year);
            return new InsightsViewModel
            {
                Year = year,
                Years = years,
                IsCurrentYear = year == current,
                AllTime = await _stats.GetUserStatsAsync(userId),
                AllTimeTopRated = await _stats.GetUserTopRatedAsync(userId, 5),
                AllTimeGenres = await _stats.GetUserGenreDistributionAsync(userId),
                Summary = await _insights.GetSummaryAsync(userId, year),
                Monthly = await _insights.GetMonthlyAsync(userId, year),
                TopGenres = await _insights.GetTopGenresAsync(userId, year, 5),
                TopDirectors = await _insights.GetTopDirectorsAsync(userId, year, 5),
                TopRated = await _insights.GetTopRatedAsync(userId, year, 6),
                FirstFilm = highlights.First,
                LastFilm = highlights.Last,
                LongestFilm = highlights.Longest,
                RatingDistribution = await _insights.GetRatingDistributionAsync(userId, year),
                GoalTarget = await _insights.GetGoalAsync(userId, year),
                Badges = InsightRepository.BuildBadges(await _insights.GetBadgeMetricsAsync(userId))
            };
        }
    }
}
