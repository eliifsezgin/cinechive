using Cinechive.Controllers;
using Cinechive.Data;
using Cinechive.Services;
using Cinechive.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;

namespace Cinechive.Areas.Admin.Controllers
{
    /// <summary>Film yönetimi: CRUD, çoklu tür (transaction), afiş yükleme/bağlantı, onay ekranlı silme.</summary>
    [Area("Admin")]
    [Authorize(Roles = "Admin")]
    public class FilmsController : BaseController
    {
        private readonly FilmRepository _films;
        private readonly DirectorRepository _directors;
        private readonly GenreRepository _genres;
        private readonly DiaryRepository _diary;
        private readonly PosterStorage _posters;
        private readonly TmdbClient _tmdb;

        public FilmsController(FilmRepository films, DirectorRepository directors, GenreRepository genres,
            DiaryRepository diary, PosterStorage posters, TmdbClient tmdb)
        {
            _films = films;
            _directors = directors;
            _genres = genres;
            _diary = diary;
            _posters = posters;
            _tmdb = tmdb;
        }

        /// <summary>
        /// (İsteğe bağlı) "Afişi TMDB'den bul": başlık + yıla göre afiş önerileri (JSON).
        /// Yalnızca sabit TMDB API adresine istek atılır; anahtar yoksa anlaşılır hata döner, form çalışmaya devam eder.
        /// </summary>
        [HttpGet]
        public async Task<IActionResult> TmdbSearch(string? title, int? year, CancellationToken cancellationToken)
        {
            var result = await _tmdb.SearchPosterOptionsAsync(title ?? string.Empty, year, cancellationToken);
            return Json(result);
        }

        /// <summary>"TMDB bağlantısını test et": tek hafif istek; sonuç gerçek sebebiyle gösterilir.</summary>
        [HttpPost]
        public async Task<IActionResult> TmdbTest(CancellationToken cancellationToken)
        {
            var result = await _tmdb.TestConnectionAsync(cancellationToken);
            if (result.Ok)
            {
                Success(result.Message);
            }
            else
            {
                Error(result.Message);
            }
            return RedirectToAction(nameof(Index));
        }

        /// <summary>
        /// Toplu afiş getirme. refreshAll=false: eksik/kırık afişler; true: yerel afişler de yenilenir (onay penceresiyle).
        /// İşlem, kullanıcı sayfadan ayrılsa da yarım kalmasın diye istek iptaline bağlanmaz.
        /// </summary>
        [HttpPost]
        public async Task<IActionResult> FetchPosters([FromServices] PosterFetchService fetcher, bool refreshAll = false)
        {
            var summary = await fetcher.RunAsync(refreshAll, CancellationToken.None);
            if (summary == null)
            {
                Error("Başka bir toplu afiş işlemi sürüyor. Bitmesini bekleyin.");
                return RedirectToAction(nameof(Index));
            }
            return View("PosterFetchResult", summary);
        }

        public async Task<IActionResult> Index([FromQuery] FilmFilter filter)
        {
            filter.PageSize = 10;
            if (string.IsNullOrEmpty(filter.Sort))
            {
                filter.Sort = "created_desc";
            }
            var vm = new FilmIndexViewModel
            {
                Filter = filter,
                Result = await _films.SearchAsync(filter),
                Genres = await _genres.GetAllAsync(),
                Directors = await _directors.GetAllAsync()
            };
            return View(vm);
        }

        public async Task<IActionResult> Details(int id)
        {
            var related = await _films.GetDeleteInfoAsync(id);
            if (related == null)
            {
                return NotFound();
            }
            var stats = await _films.GetStatsAsync(id);
            return View(new AdminFilmDetailViewModel
            {
                Film = related.Film,
                Related = related,
                AvgRating = stats.Avg,
                RecentLogs = await _diary.GetRecentForFilmAsync(id, 10)
            });
        }

        /// <summary>TMDB'den film arama sayfası: sonuçlar, sitede olanlar işaretli; "Hızlı ekle" veya "Düzenleyerek ekle".</summary>
        [HttpGet]
        public async Task<IActionResult> TmdbImport(string? q, CancellationToken cancellationToken)
        {
            var vm = new TmdbImportViewModel { Query = q?.Trim() ?? string.Empty, IsConfigured = _tmdb.IsConfigured };
            if (vm.Query.Length > 0 && _tmdb.IsConfigured)
            {
                var (result, movies) = await _tmdb.SearchMoviesAsync(vm.Query, cancellationToken);
                if (!result.Ok)
                {
                    vm.Error = result.Message;
                }
                else
                {
                    foreach (var m in movies.OrderByDescending(m => m.VoteCount).Take(20))
                    {
                        int existing = m.Id > 0 ? await _films.GetFilmIdByTmdbIdAsync(m.Id) : 0;
                        vm.Results.Add(new TmdbImportItem(m, existing == 0 ? null : existing));
                    }
                }
            }
            return View(vm);
        }

        /// <summary>
        /// Tek tıkla ekleme: TMDB bilgileriyle film doğrudan kaydedilir (yönetmen yoksa eklenir).
        /// Eksik bilgi varsa (yıl, süre, eşleşen tür) form TMDB bilgileriyle doldurulmuş olarak açılır.
        /// </summary>
        [HttpPost]
        public async Task<IActionResult> TmdbQuickAdd(int tmdbId, CancellationToken cancellationToken)
        {
            int existing = await _films.GetFilmIdByTmdbIdAsync(tmdbId);
            if (existing > 0)
            {
                Error("Bu film sitede zaten var.");
                return RedirectToAction(nameof(Details), new { id = existing });
            }
            var (result, details) = await _tmdb.GetMovieDetailsAsync(tmdbId, cancellationToken);
            if (!result.Ok || details == null)
            {
                Error(result.Message);
                return RedirectToAction(nameof(TmdbImport));
            }
            var (model, missing) = await BuildFromTmdbAsync(details);
            if (missing.Count > 0)
            {
                Error("Hızlı eklenemedi: " + string.Join(", ", missing) + ". Formu tamamlayıp kaydedin.");
                return RedirectToAction(nameof(Create), new { tmdbId });
            }
            if (await _films.ExistsAsync(model.Title, model.ReleaseYear!.Value))
            {
                Error($"\"{model.Title}\" ({model.ReleaseYear}) zaten kayıtlı. Gerekirse o filmin TMDB kimliğini düzenleme sayfasından girin.");
                return RedirectToAction(nameof(TmdbImport));
            }
            try
            {
                await ResolveNewDirectorAsync(model);
                // Afiş: TMDB'nin verdiği gerçek adres (yoksa boş kalır)
                model.PosterUrl = PosterStorage.IsValidHttpsLink(model.PosterLink) ? model.PosterLink : null;
                int id = await _films.CreateAsync(model);
                Success($"\"{model.Title}\" TMDB'den eklendi.");
                return RedirectToAction(nameof(Details), new { id });
            }
            catch (SqlException ex)
            {
                Error(SqlHelper.ToUserMessage(ex));
                return RedirectToAction(nameof(TmdbImport));
            }
        }

        /// <summary>TMDB kimliği boş filmleri kesin kuralla (başlık + yıl) eşleştirir; oyuncu/fragman için gerekir.</summary>
        [HttpPost]
        public async Task<IActionResult> MatchTmdb([FromServices] TmdbMatchService matcher)
        {
            var summary = await matcher.RunAsync(CancellationToken.None);
            if (summary == null)
            {
                Error("Başka bir eşleştirme işlemi sürüyor. Bitmesini bekleyin.");
            }
            else if (summary.Fatal != null)
            {
                Error(summary.Fatal);
            }
            else if (summary.Total == 0)
            {
                Success("Tüm filmlerin TMDB kimliği zaten var.");
            }
            else
            {
                string msg = $"{summary.Total} filmden {summary.Matched} tanesi eşleştirildi.";
                if (summary.Failures.Count > 0)
                {
                    msg += " Eşleşmeyenler: " + string.Join(" · ", summary.Failures.Take(8))
                         + (summary.Failures.Count > 8 ? $" (+{summary.Failures.Count - 8})" : "");
                }
                if (summary.Failures.Count == 0) Success(msg); else Error(msg);
            }
            return RedirectToAction(nameof(Index));
        }

        [HttpGet]
        public async Task<IActionResult> Create(int? tmdbId, CancellationToken cancellationToken)
        {
            var vm = new FilmFormViewModel();
            if (tmdbId > 0)
            {
                int existing = await _films.GetFilmIdByTmdbIdAsync(tmdbId.Value);
                if (existing > 0)
                {
                    Error("Bu film sitede zaten var.");
                    return RedirectToAction(nameof(Details), new { id = existing });
                }
                var (result, details) = await _tmdb.GetMovieDetailsAsync(tmdbId.Value, cancellationToken);
                if (result.Ok && details != null)
                {
                    (vm, _) = await BuildFromTmdbAsync(details);
                    ViewBag.FromTmdb = true;
                }
                else
                {
                    Error(result.Message);
                }
            }
            await FillListsAsync(vm);
            return View(vm);
        }

        [HttpPost]
        [RequestSizeLimit(PosterStorage.MaxRequestBytes)]
        [RequestFormLimits(MultipartBodyLengthLimit = PosterStorage.MaxRequestBytes)]
        public async Task<IActionResult> Create(FilmFormViewModel model)
        {
            model.PosterUrl = null;
            PrepareNewDirector(model);
            await ValidateFilmAsync(model, null);
            await ValidatePosterInputAsync(model);
            if (!ModelState.IsValid)
            {
                await FillListsAsync(model);
                return View(model);
            }

            await ResolveNewDirectorAsync(model);
            string? savedFile = await ApplyPosterChoiceAsync(model, existingPosterUrl: null);
            try
            {
                int id = await _films.CreateAsync(model);
                Success($"\"{model.Title}\" eklendi.");
                return RedirectToAction(nameof(Details), new { id });
            }
            catch (SqlException ex)
            {
                _posters.DeleteIfLocal(savedFile);   // kayıt olmadıysa yeni yüklenen dosya diskte sahipsiz kalmasın
                model.PosterUrl = null;
                ModelState.AddModelError(string.Empty, SqlHelper.ToUserMessage(ex));
                await FillListsAsync(model);
                return View(model);
            }
        }

        [HttpGet]
        public async Task<IActionResult> Edit(int id)
        {
            var film = await _films.GetByIdAsync(id);
            if (film == null)
            {
                return NotFound();
            }
            var vm = new FilmFormViewModel
            {
                FilmId = film.FilmId,
                Title = film.Title,
                OriginalTitle = film.OriginalTitle,
                ReleaseYear = film.ReleaseYear,
                DurationMinutes = film.DurationMinutes,
                Synopsis = film.Synopsis,
                PosterUrl = film.PosterUrl,
                DirectorId = film.DirectorId,
                TmdbId = film.TmdbId,
                SelectedGenreIds = film.Genres.Select(g => g.GenreId).ToList()
            };
            await FillListsAsync(vm);
            return View(vm);
        }

        [HttpPost]
        [RequestSizeLimit(PosterStorage.MaxRequestBytes)]
        [RequestFormLimits(MultipartBodyLengthLimit = PosterStorage.MaxRequestBytes)]
        public async Task<IActionResult> Edit(int id, FilmFormViewModel model)
        {
            var existing = await _films.GetByIdAsync(id);
            if (existing == null)
            {
                return NotFound();
            }
            model.FilmId = id;
            model.PosterUrl = existing.PosterUrl;   // mevcut afiş DB'den okunur; formdan gelen değere güvenilmez
            PrepareNewDirector(model);
            await ValidateFilmAsync(model, id);
            await ValidatePosterInputAsync(model);
            if (!ModelState.IsValid)
            {
                await FillListsAsync(model);
                return View(model);
            }
            await ResolveNewDirectorAsync(model);

            string? savedFile = await ApplyPosterChoiceAsync(model, existing.PosterUrl);
            try
            {
                await _films.UpdateAsync(model);
            }
            catch (SqlException ex)
            {
                _posters.DeleteIfLocal(savedFile);
                model.PosterUrl = existing.PosterUrl;
                ModelState.AddModelError(string.Empty, SqlHelper.ToUserMessage(ex));
                await FillListsAsync(model);
                return View(model);
            }

            // Afiş değiştiyse/kaldırıldıysa eski yerel dosyayı (başka film kullanmıyorsa) diskten sil
            if (!string.Equals(existing.PosterUrl, model.PosterUrl, StringComparison.Ordinal))
            {
                await DeleteUnusedPosterAsync(existing.PosterUrl, id);
            }
            Success($"\"{model.Title}\" güncellendi.");
            return RedirectToAction(nameof(Details), new { id });
        }

        /// <summary>Silme ONAY ekranı: filme bağlı silinecek kayıt sayıları gösterilir.</summary>
        [HttpGet]
        public async Task<IActionResult> Delete(int id)
        {
            var info = await _films.GetDeleteInfoAsync(id);
            if (info == null)
            {
                return NotFound();
            }
            return View(info);
        }

        [HttpPost, ActionName("Delete")]
        public async Task<IActionResult> DeleteConfirmed(int id)
        {
            var film = await _films.GetByIdAsync(id);
            if (film == null)
            {
                return NotFound();
            }
            try
            {
                await _films.DeleteAsync(id);
                await DeleteUnusedPosterAsync(film.PosterUrl, id);
                Success($"\"{film.Title}\" ve ilişkili tüm kayıtları silindi.");
            }
            catch (SqlException ex)
            {
                Error(SqlHelper.ToUserMessage(ex));
            }
            return RedirectToAction(nameof(Index));
        }

        /// <summary>Sunucu tarafı ek doğrulamalar: en az bir tür, geçerli yönetmen/tür, mükerrer başlık+yıl.</summary>
        private async Task ValidateFilmAsync(FilmFormViewModel model, int? excludeId)
        {
            model.SelectedGenreIds ??= new List<int>();
            if (model.SelectedGenreIds.Count == 0)
            {
                ModelState.AddModelError(nameof(model.SelectedGenreIds), "En az bir tür seçiniz.");
            }
            else
            {
                var validGenreIds = (await _genres.GetAllAsync()).Select(g => g.GenreId).ToHashSet();
                if (model.SelectedGenreIds.Any(gid => !validGenreIds.Contains(gid)))
                {
                    ModelState.AddModelError(nameof(model.SelectedGenreIds), "Geçersiz tür seçimi.");
                }
            }
            if (model.DirectorId.HasValue && await _directors.GetByIdAsync(model.DirectorId.Value) == null)
            {
                ModelState.AddModelError(nameof(model.DirectorId), "Geçersiz yönetmen.");
            }
            if (ModelState.IsValid && model.ReleaseYear.HasValue
                && await _films.ExistsAsync(model.Title, model.ReleaseYear.Value, excludeId))
            {
                ModelState.AddModelError(nameof(model.Title), "Bu başlık ve yılda bir film zaten kayıtlı.");
            }
            if (model.TmdbId > 0 && await _films.TmdbIdExistsAsync(model.TmdbId.Value, excludeId))
            {
                ModelState.AddModelError(nameof(model.TmdbId), "Bu TMDB kimliği başka bir filme atanmış.");
            }
        }

        /// <summary>
        /// Yönetmen listeden seçilmemiş ama "yeni yönetmen adı" doluysa zorunlu yönetmen hatası kaldırılır;
        /// kayıt anında bu adla yönetmen bulunur ya da eklenir.
        /// </summary>
        private void PrepareNewDirector(FilmFormViewModel model)
        {
            if (!model.DirectorId.HasValue && !string.IsNullOrWhiteSpace(model.NewDirectorName))
            {
                ModelState.Remove(nameof(model.DirectorId));
            }
            else
            {
                model.NewDirectorName = null;
            }
        }

        private async Task ResolveNewDirectorAsync(FilmFormViewModel model)
        {
            if (!model.DirectorId.HasValue && !string.IsNullOrWhiteSpace(model.NewDirectorName))
            {
                model.DirectorId = await _directors.GetOrCreateIdAsync(model.NewDirectorName);
            }
        }

        /// <summary>TMDB tür adı (Türkçe) → sitedeki tür adı eşleştirmesi için eş anlamlılar.</summary>
        private static readonly Dictionary<string, string> GenreSynonyms = new(StringComparer.Ordinal)
        {
            [TmdbClient.NormalizeTitle("Vahşi Batı")] = TmdbClient.NormalizeTitle("Western"),
            [TmdbClient.NormalizeTitle("Müzik")] = TmdbClient.NormalizeTitle("Müzikal"),
            [TmdbClient.NormalizeTitle("Science Fiction")] = TmdbClient.NormalizeTitle("Bilim Kurgu"),
            [TmdbClient.NormalizeTitle("Thriller")] = TmdbClient.NormalizeTitle("Gerilim"),
            [TmdbClient.NormalizeTitle("Crime")] = TmdbClient.NormalizeTitle("Suç"),
            [TmdbClient.NormalizeTitle("Drama")] = TmdbClient.NormalizeTitle("Dram")
        };

        /// <summary>
        /// TMDB ayrıntısından form modeli kurar. Yalnızca TMDB'nin verdiği bilgiler kullanılır; olmayan alan boş bırakılır.
        /// Dönen liste, hızlı eklemeyi engelleyen eksikleri içerir.
        /// </summary>
        private async Task<(FilmFormViewModel Model, List<string> Missing)> BuildFromTmdbAsync(TmdbMovieDetails d)
        {
            var model = new FilmFormViewModel
            {
                TmdbId = d.Id,
                Title = (d.Title.Length > 0 ? d.Title : d.OriginalTitle).Trim(),
                OriginalTitle = d.OriginalTitle.Length > 0 && d.OriginalTitle != d.Title ? d.OriginalTitle.Trim() : null,
                ReleaseYear = d.Year is >= 1888 and <= 2100 ? d.Year : null,
                DurationMinutes = d.Runtime is >= 1 and <= 600 ? d.Runtime : null,
                Synopsis = d.Overview.Length == 0 ? null : d.Overview.Length <= 1000 ? d.Overview : d.Overview[..997].TrimEnd() + "...",
                PosterLink = d.PosterUrl
            };
            if (model.Title.Length > 200) model.Title = model.Title[..200];
            if (model.OriginalTitle?.Length > 200) model.OriginalTitle = model.OriginalTitle[..200];

            var localGenres = await _genres.GetAllAsync();
            foreach (string tmdbGenre in d.Genres)
            {
                string key = TmdbClient.NormalizeTitle(tmdbGenre);
                if (GenreSynonyms.TryGetValue(key, out var mapped)) key = mapped;
                var match = localGenres.FirstOrDefault(g => TmdbClient.NormalizeTitle(g.GenreName) == key);
                if (match != null && !model.SelectedGenreIds.Contains(match.GenreId))
                {
                    model.SelectedGenreIds.Add(match.GenreId);
                }
            }

            string? directorName = d.Directors.FirstOrDefault();
            if (directorName != null)
            {
                var localDirectors = await _directors.GetAllAsync();
                string wanted = TmdbClient.NormalizeTitle(directorName);
                var match = localDirectors.FirstOrDefault(x => TmdbClient.NormalizeTitle(x.FullName) == wanted);
                if (match != null) model.DirectorId = match.DirectorId;
                else model.NewDirectorName = directorName.Length <= 100 ? directorName : directorName[..100];
            }

            var missing = new List<string>();
            if (!model.ReleaseYear.HasValue) missing.Add("yapım yılı yok");
            if (!model.DurationMinutes.HasValue) missing.Add("süre yok");
            if (model.SelectedGenreIds.Count == 0) missing.Add("sitedeki türlerle eşleşen tür yok");
            if (!model.DirectorId.HasValue && model.NewDirectorName == null) missing.Add("yönetmen bilgisi yok");
            return (model, missing);
        }

        /// <summary>
        /// Afiş girdilerini doğrular (dosya: uzantı + boyut + imza; bağlantı: https Uri).
        /// Hatalar hem alanın altına (ModelState) hem de üstteki uyarıya (TempData) yazılır.
        /// </summary>
        private async Task ValidatePosterInputAsync(FilmFormViewModel model)
        {
            bool hasFile = model.PosterFile != null && model.PosterFile.Length > 0;
            bool hasLink = !string.IsNullOrWhiteSpace(model.PosterLink);

            if (hasFile && hasLink)
            {
                PosterError(nameof(model.PosterLink), "Afiş için dosya veya bağlantıdan yalnızca birini kullanın.");
                return;
            }
            if (hasFile)
            {
                string? error = await PosterStorage.ValidateUploadAsync(model.PosterFile!);
                if (error != null)
                {
                    PosterError(nameof(model.PosterFile), error);
                }
            }
            else if (hasLink && !PosterStorage.IsValidHttpsLink(model.PosterLink))
            {
                PosterError(nameof(model.PosterLink), "Geçersiz bağlantı. Yalnızca https:// ile başlayan geçerli bir adres girin.");
            }
        }

        private void PosterError(string field, string message)
        {
            ModelState.AddModelError(field, message);
            // Tarayıcılar güvenlik gereği seçilen dosyayı yeniden gösterilen formda tutmaz; kullanıcıyı uyar.
            Error(field == nameof(FilmFormViewModel.PosterFile)
                ? message + " Dosyayı yeniden seçmeniz gerekir."
                : message);
        }

        /// <summary>
        /// Doğrulama geçtikten sonra model.PosterUrl'in son değerini belirler.
        /// Öncelik: yeni dosya → yeni bağlantı → "kaldır" → mevcut afiş korunur.
        /// Yeni dosya kaydedildiyse yolunu döndürür (DB hatasında geri silmek için).
        /// </summary>
        private async Task<string?> ApplyPosterChoiceAsync(FilmFormViewModel model, string? existingPosterUrl)
        {
            if (model.PosterFile != null && model.PosterFile.Length > 0)
            {
                model.PosterUrl = await _posters.SaveAsync(model.PosterFile);
                return model.PosterUrl;
            }
            if (!string.IsNullOrWhiteSpace(model.PosterLink))
            {
                model.PosterUrl = model.PosterLink.Trim();
            }
            else if (model.RemovePoster)
            {
                model.PosterUrl = null;
            }
            else
            {
                model.PosterUrl = existingPosterUrl;
            }
            return null;
        }

        /// <summary>Eski afiş yerel dosyaysa ve başka hiçbir film aynı dosyayı kullanmıyorsa diskten siler.</summary>
        private async Task DeleteUnusedPosterAsync(string? posterUrl, int filmId)
        {
            if (!PosterStorage.TryGetLocalFileName(posterUrl, out _))
            {
                return;
            }
            if (await _films.CountOtherFilmsWithPosterAsync(posterUrl!, filmId) == 0)
            {
                _posters.DeleteIfLocal(posterUrl);
            }
        }

        private async Task FillListsAsync(FilmFormViewModel model)
        {
            model.Directors = await _directors.GetAllAsync();
            model.Genres = await _genres.GetAllAsync();
        }
    }
}
