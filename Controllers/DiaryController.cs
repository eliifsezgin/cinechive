using Cinechive.Data;
using Cinechive.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;

namespace Cinechive.Controllers
{
    /// <summary>
    /// Günlük (log) CRUD. Kullanıcı YALNIZCA kendi kayıtlarını görür/düzenler/siler:
    /// repository sorgularında "WHERE LogId = @id AND UserId = @currentUserId" kullanılır.
    /// </summary>
    [Authorize]
    public class DiaryController : BaseController
    {
        private readonly DiaryRepository _diary;
        private readonly FilmRepository _films;
        private readonly MemoryRepository _memories;
        private readonly PartyRepository _parties;

        public DiaryController(DiaryRepository diary, FilmRepository films, MemoryRepository memories, PartyRepository parties)
        {
            _memories = memories;
            _parties = parties;
            _diary = diary;
            _films = films;
        }

        public async Task<IActionResult> Index([FromQuery] DiaryFilter filter)
        {
            filter.PageSize = 10;
            if (filter.MinStars is < 1 or > 5)
            {
                filter.MinStars = null;
            }
            var vm = new DiaryIndexViewModel
            {
                Filter = filter,
                Result = await _diary.SearchForUserAsync(CurrentUserId, filter),
                Years = await _diary.GetYearsForUserAsync(CurrentUserId)
            };
            return View(vm);
        }

        [HttpGet]
        public async Task<IActionResult> Create(int? filmId, int? partyId)
        {
            var vm = new DiaryFormViewModel { WatchedDate = DateTime.Today };
            if (filmId.HasValue)
            {
                var film = await _films.GetByIdAsync(filmId.Value);
                if (film == null)
                {
                    return NotFound();
                }
                vm.FilmId = film.FilmId;
                vm.FilmTitle = film.Title;
                vm.FilmYear = film.ReleaseYear;
                vm.IsRewatch = await _diary.CountForUserAndFilmAsync(CurrentUserId, film.FilmId) > 0;
            }
            else
            {
                vm.Films = await _films.GetAllShortAsync();
            }
            if (partyId.HasValue)
            {
                // Film gecesinden gelindi: tarih ve katılanlar hazır gelir (yalnızca gecenin üyesine)
                var party = await _parties.GetAsync(partyId.Value, CurrentUserId);
                if (party != null)
                {
                    var names = (await _parties.GetMembersAsync(partyId.Value))
                        .Where(m => m.Reply == PartyReply.Joined && m.UserId != CurrentUserId).Select(m => m.Username);
                    string company = string.Join(", ", names);
                    vm.Company = company.Length > 150 ? company[..150] : company;
                    vm.WatchedDate = party.EventDate.Date <= DateTime.Today ? party.EventDate.Date : DateTime.Today;
                }
            }
            return await FormAsync(vm);
        }

        [HttpPost]
        public async Task<IActionResult> Create(DiaryFormViewModel model)
        {
            var film = model.FilmId.HasValue ? await _films.GetByIdAsync(model.FilmId.Value) : null;
            if (model.FilmId.HasValue && film == null)
            {
                ModelState.AddModelError(nameof(model.FilmId), "Seçilen film bulunamadı.");
            }

            // Aynı film + aynı tarih için ikinci log engellenir
            if (ModelState.IsValid && film != null
                && await _diary.ExistsSameDateAsync(CurrentUserId, film.FilmId, model.WatchedDate!.Value))
            {
                ModelState.AddModelError(nameof(model.WatchedDate), "Bu filmi bu tarihte zaten logladınız. Tekrar izleme için farklı bir tarih seçin.");
            }

            if (!ModelState.IsValid || film == null)
            {
                await RefillFormAsync(model);
                return await FormAsync(model);
            }

            try
            {
                decimal rating = model.RatingHalfStars!.Value / 2m;
                await _diary.CreateAsync(CurrentUserId, film.FilmId, model.WatchedDate!.Value, rating,
                    model.ReviewText, model.IsRewatch, model.ContainsSpoiler,
                    LogMemory.From(model.Company, model.Place, model.Mood, model.MemoryNote));
            }
            catch (SqlException ex)
            {
                ModelState.AddModelError(string.Empty, SqlHelper.ToUserMessage(ex));
                await RefillFormAsync(model);
                return await FormAsync(model);
            }

            Success($"\"{film.Title}\" günlüğünüze eklendi.");
            return RedirectToAction(nameof(Index));
        }

        [HttpGet]
        public async Task<IActionResult> Edit(int id)
        {
            // Kayıt bu kullanıcıya ait değilse null döner -> 404 (başkasının logunun varlığı da belli edilmez)
            var log = await _diary.GetForUserAsync(id, CurrentUserId);
            if (log == null)
            {
                return NotFound();
            }
            var vm = new DiaryFormViewModel
            {
                LogId = log.LogId,
                FilmId = log.FilmId,
                FilmTitle = log.FilmTitle,
                FilmYear = log.ReleaseYear,
                WatchedDate = log.WatchedDate,
                RatingHalfStars = (int)(log.Rating * 2),
                ReviewText = log.ReviewText,
                IsRewatch = log.IsRewatch,
                ContainsSpoiler = log.ContainsSpoiler
            };
            var memory = await _memories.GetAsync(id, CurrentUserId);
            vm.Company = memory?.Company;
            vm.Place = memory?.Place;
            vm.Mood = memory?.Mood;
            vm.MemoryNote = memory?.Note;
            return await FormAsync(vm);
        }

        [HttpPost]
        public async Task<IActionResult> Edit(int id, DiaryFormViewModel model)
        {
            var existing = await _diary.GetForUserAsync(id, CurrentUserId);
            if (existing == null)
            {
                return NotFound();
            }
            model.LogId = id;
            model.FilmId = existing.FilmId; // film değiştirilemez; formdan gelen değere güvenilmez
            model.FilmTitle = existing.FilmTitle;
            model.FilmYear = existing.ReleaseYear;
            ModelState.Remove(nameof(model.FilmId));

            if (ModelState.IsValid
                && await _diary.ExistsSameDateAsync(CurrentUserId, existing.FilmId, model.WatchedDate!.Value, id))
            {
                ModelState.AddModelError(nameof(model.WatchedDate), "Bu filmi bu tarihte zaten logladınız.");
            }
            if (!ModelState.IsValid)
            {
                return await FormAsync(model);
            }

            try
            {
                int affected = await _diary.UpdateAsync(id, CurrentUserId, model.WatchedDate!.Value,
                    model.RatingHalfStars!.Value / 2m, model.ReviewText, model.IsRewatch, model.ContainsSpoiler,
                    LogMemory.From(model.Company, model.Place, model.Mood, model.MemoryNote));
                if (affected == 0)
                {
                    return NotFound();
                }
            }
            catch (SqlException ex)
            {
                ModelState.AddModelError(string.Empty, SqlHelper.ToUserMessage(ex));
                return await FormAsync(model);
            }

            Success("Günlük kaydı güncellendi.");
            return RedirectToAction(nameof(Index));
        }

        /// <summary>Silme: POST + antiforgery, modal ile onaylanır. WHERE LogId AND UserId.</summary>
        [HttpPost]
        public async Task<IActionResult> Delete(int id)
        {
            int affected = await _diary.DeleteAsync(id, CurrentUserId);
            if (affected == 0)
            {
                Error("Kayıt bulunamadı veya bu kaydı silme yetkiniz yok.");
            }
            else
            {
                Success("Günlük kaydı silindi.");
            }
            return RedirectToAction(nameof(Index));
        }

        /// <summary>Formu, daha önce yazılan kişi ve yer önerileriyle birlikte gösterir.</summary>
        private async Task<IActionResult> FormAsync(DiaryFormViewModel model)
        {
            var past = await _memories.GetAllAsync(CurrentUserId);
            var tr = MemoryIndexViewModel.Tr;
            model.KnownCompanies = past.Where(m => m.Memory.Company != null).Select(m => m.Memory.Company!).Distinct(tr).Take(15).ToList();
            model.KnownPlaces = past.Where(m => m.Memory.Place != null).Select(m => m.Memory.Place!).Distinct(tr).Take(15).ToList();
            return View(model);
        }

        private async Task RefillFormAsync(DiaryFormViewModel model)
        {
            if (model.FilmId.HasValue)
            {
                var film = await _films.GetByIdAsync(model.FilmId.Value);
                if (film != null)
                {
                    model.FilmTitle = film.Title;
                    model.FilmYear = film.ReleaseYear;
                    return;
                }
            }
            model.FilmId = null;
            model.Films = await _films.GetAllShortAsync();
        }
    }
}
