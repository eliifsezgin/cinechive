using Cinechive.Data;
using Cinechive.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Cinechive.Controllers
{
    /// <summary>
    /// Birlikte izleme gecesi: ev sahibi davet eder, katılanlar film önerip oylar, ev sahibi kazananı duyurur.
    /// Geceyi yalnızca davetliler görebilir; davetli olmayana 404 döner.
    /// </summary>
    [Authorize]
    public class PartyController : BaseController
    {
        private readonly PartyRepository _parties;

        public PartyController(PartyRepository parties)
        {
            _parties = parties;
        }

        public async Task<IActionResult> Index() => View(await _parties.GetForUserAsync(CurrentUserId));

        [HttpGet]
        public async Task<IActionResult> Create(string? invite)
        {
            // Varsayılan: gelecek cumartesi 20:30
            var day = DateTime.Today.AddDays(1);
            while (day.DayOfWeek != DayOfWeek.Saturday)
            {
                day = day.AddDays(1);
            }
            var vm = new PartyFormViewModel
            {
                Title = "Film gecesi",
                EventDate = day.AddHours(20).AddMinutes(30),
                Candidates = await _parties.GetCandidatesAsync(CurrentUserId)
            };
            vm.Invitees = vm.Candidates.Where(c => c.Username == invite).Select(c => c.UserId).ToList();
            return View(vm);
        }

        [HttpPost]
        public async Task<IActionResult> Create([Bind("Title,EventDate,Note,Invitees")] PartyFormViewModel model)
        {
            model.Invitees ??= new List<int>();
            if (model.Invitees.Count >= PartyRepository.MaxMembers)
            {
                ModelState.AddModelError(nameof(model.Invitees), $"En fazla {PartyRepository.MaxMembers - 1} kişi davet edebilirsin.");
            }
            if (!ModelState.IsValid)
            {
                model.Candidates = await _parties.GetCandidatesAsync(CurrentUserId);
                return View(model);
            }
            string? note = string.IsNullOrWhiteSpace(model.Note) ? null : model.Note.Trim();
            int id = await _parties.CreateAsync(CurrentUserId, model.Title.Trim(), note, model.EventDate!.Value, model.Invitees);
            Success("Film gecesi kuruldu. Şimdi ilk filmi öner!");
            return RedirectToAction(nameof(Details), new { id });
        }

        public async Task<IActionResult> Details(int id)
        {
            var party = await _parties.GetAsync(id, CurrentUserId);
            if (party == null)
            {
                return NotFound();
            }
            var vm = new PartyDetailsViewModel
            {
                Party = party,
                CurrentUserId = CurrentUserId,
                Members = await _parties.GetMembersAsync(id),
                Films = await _parties.GetFilmsAsync(id, CurrentUserId)
            };
            if (vm.CanTakePart)
            {
                vm.Suggestions = await _parties.GetSuggestionsAsync(id, 6);
            }
            if (vm.IsHost && party.Status == PartyStatus.Open)
            {
                vm.Candidates = await _parties.GetCandidatesAsync(CurrentUserId, id);
            }
            return View(vm);
        }

        [HttpPost]
        public async Task<IActionResult> Reply(int id, bool join)
        {
            if (await _parties.ReplyAsync(id, CurrentUserId, join))
            {
                Success(join ? "Harika, geceye katılıyorsun!" : "Katılmayacağın kaydedildi.");
            }
            else
            {
                Error("Yanıtın kaydedilemedi.");
            }
            return RedirectToAction(nameof(Details), new { id });
        }

        [HttpPost]
        public async Task<IActionResult> Invite(int id, List<int> invitees)
        {
            int n = await _parties.InviteAsync(id, CurrentUserId, invitees ?? new List<int>());
            if (n > 0) Success($"{n} kişi davet edildi.");
            else Error("Kimse davet edilmedi. En az bir kişi seçmelisin.");
            return RedirectToAction(nameof(Details), new { id });
        }

        [HttpPost]
        public async Task<IActionResult> AddFilm(int id, int filmId)
        {
            switch (await _parties.AddFilmAsync(id, CurrentUserId, filmId))
            {
                case PartyAddResult.Ok: Success("Film önerildi, oyun da verildi."); break;
                case PartyAddResult.Duplicate: Error("Bu film zaten önerilmiş; ona oy verebilirsin."); break;
                case PartyAddResult.Limit: Error($"En fazla {PartyRepository.MaxFilmsPerMember} film önerebilirsin."); break;
                case PartyAddResult.FilmMissing: Error("Film bulunamadı. Listeden bir film seç."); break;
                default: Error("Bu geceye film öneremezsin."); break;
            }
            return Films(id);
        }

        [HttpPost]
        public async Task<IActionResult> RemoveFilm(int id, int filmId)
        {
            if (await _parties.RemoveFilmAsync(id, CurrentUserId, filmId)) Success("Öneri kaldırıldı.");
            else Error("Bu öneriyi kaldıramazsın.");
            return Films(id);
        }

        [HttpPost]
        public async Task<IActionResult> Vote(int id, int filmId, bool vote)
        {
            if (!await _parties.VoteAsync(id, CurrentUserId, filmId, vote))
            {
                Error("Oyun kaydedilemedi; oylama kapanmış olabilir.");
            }
            return Films(id);
        }

        [HttpPost]
        public async Task<IActionResult> Decide(int id)
        {
            if (await _parties.DecideAsync(id, CurrentUserId)) Success("Oylama bitti, kazanan film belli oldu!");
            else Error("Kazanan belirlenemedi. En az bir oy gerekiyor.");
            return RedirectToAction(nameof(Details), new { id });
        }

        [HttpPost]
        public async Task<IActionResult> Cancel(int id)
        {
            if (await _parties.CancelAsync(id, CurrentUserId)) Success("Gece iptal edildi, davetlilere haber verildi.");
            else Error("Bu geceyi iptal edemezsin.");
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        public async Task<IActionResult> Delete(int id)
        {
            if (await _parties.DeleteAsync(id, CurrentUserId)) Success("Gece silindi.");
            else Error("Yalnızca iptal ettiğin geceleri silebilirsin.");
            return RedirectToAction(nameof(Index));
        }

        private IActionResult Films(int id) => RedirectToAction(nameof(Details), "Party", new { id }, "filmler");
    }
}
