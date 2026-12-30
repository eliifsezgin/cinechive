using Cinechive.Data;
using Cinechive.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;

namespace Cinechive.Controllers
{
    /// <summary>
    /// Özel listeler (Öncelik 2). Sahibi listeyi düzenler/siler, film ekler/çıkarır.
    /// Başkaları yalnızca herkese açık listeleri görüntüleyebilir.
    /// </summary>
    [Authorize]
    public class ListsController : BaseController
    {
        private readonly ListRepository _lists;
        private readonly FilmRepository _films;

        public ListsController(ListRepository lists, FilmRepository films)
        {
            _lists = lists;
            _films = films;
        }

        public async Task<IActionResult> Index()
        {
            return View(await _lists.GetForUserAsync(CurrentUserId, onlyPublic: false));
        }

        [AllowAnonymous]
        public async Task<IActionResult> Details(int id)
        {
            var list = await _lists.GetByIdAsync(id);
            bool isOwner = list != null && User.Identity?.IsAuthenticated == true && list.UserId == CurrentUserId;
            // Özel liste sahibinden başkasına gösterilmez (varlığı da belli edilmez)
            if (list == null || (!list.IsPublic && !isOwner))
            {
                return NotFound();
            }
            var vm = new ListDetailViewModel
            {
                List = list,
                Items = await _lists.GetItemsAsync(id),
                IsOwner = isOwner
            };
            if (isOwner)
            {
                var inList = vm.Items.Select(i => i.FilmId).ToHashSet();
                vm.AvailableFilms = (await _films.GetAllShortAsync()).Where(f => !inList.Contains(f.FilmId)).ToList();
            }
            return View(vm);
        }

        [HttpGet]
        public IActionResult Create()
        {
            return View(new ListFormViewModel());
        }

        [HttpPost]
        public async Task<IActionResult> Create(ListFormViewModel model)
        {
            if (ModelState.IsValid && await _lists.NameExistsAsync(CurrentUserId, model.ListName))
            {
                ModelState.AddModelError(nameof(model.ListName), "Bu isimde bir listeniz zaten var.");
            }
            if (!ModelState.IsValid)
            {
                return View(model);
            }
            try
            {
                int id = await _lists.CreateAsync(CurrentUserId, model);
                Success("Liste oluşturuldu. Şimdi film ekleyebilirsiniz.");
                return RedirectToAction(nameof(Details), new { id });
            }
            catch (SqlException ex)
            {
                ModelState.AddModelError(string.Empty, SqlHelper.ToUserMessage(ex));
                return View(model);
            }
        }

        [HttpGet]
        public async Task<IActionResult> Edit(int id)
        {
            var list = await _lists.GetByIdAsync(id);
            if (list == null || list.UserId != CurrentUserId)
            {
                return NotFound();
            }
            return View(new ListFormViewModel
            {
                ListId = list.ListId,
                ListName = list.ListName,
                Description = list.Description,
                IsPublic = list.IsPublic
            });
        }

        [HttpPost]
        public async Task<IActionResult> Edit(int id, ListFormViewModel model)
        {
            model.ListId = id;
            if (ModelState.IsValid && await _lists.NameExistsAsync(CurrentUserId, model.ListName, id))
            {
                ModelState.AddModelError(nameof(model.ListName), "Bu isimde bir listeniz zaten var.");
            }
            if (!ModelState.IsValid)
            {
                return View(model);
            }
            try
            {
                // WHERE ListId AND UserId: başkasının listesi güncellenemez
                if (await _lists.UpdateAsync(CurrentUserId, model) == 0)
                {
                    return NotFound();
                }
            }
            catch (SqlException ex)
            {
                ModelState.AddModelError(string.Empty, SqlHelper.ToUserMessage(ex));
                return View(model);
            }
            Success("Liste güncellendi.");
            return RedirectToAction(nameof(Details), new { id });
        }

        [HttpPost]
        public async Task<IActionResult> Delete(int id)
        {
            if (await _lists.DeleteAsync(CurrentUserId, id) == 0)
            {
                Error("Liste bulunamadı veya silme yetkiniz yok.");
            }
            else
            {
                Success("Liste silindi.");
            }
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        public async Task<IActionResult> AddItem(int listId, int filmId, string? returnUrl)
        {
            if (await _films.GetByIdAsync(filmId) == null)
            {
                return NotFound();
            }
            string result;
            try
            {
                result = await _lists.AddItemAsync(CurrentUserId, listId, filmId);
            }
            catch (SqlException ex)
            {
                result = SqlHelper.IsDuplicate(ex) ? "duplicate" : "error";
            }

            switch (result)
            {
                case "ok": Success("Film listeye eklendi."); break;
                case "duplicate": Error("Bu film zaten bu listede."); break;
                case "notfound": Error("Liste bulunamadı veya size ait değil."); break;
                default: Error("Film listeye eklenemedi."); break;
            }

            if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl))
            {
                return LocalRedirect(returnUrl);
            }
            return RedirectToAction(nameof(Details), new { id = listId });
        }

        [HttpPost]
        public async Task<IActionResult> RemoveItem(int listId, int filmId)
        {
            if (await _lists.RemoveItemAsync(CurrentUserId, listId, filmId) > 0)
            {
                Success("Film listeden çıkarıldı.");
            }
            else
            {
                Error("Film listede bulunamadı veya yetkiniz yok.");
            }
            return RedirectToAction(nameof(Details), new { id = listId });
        }
    }
}
