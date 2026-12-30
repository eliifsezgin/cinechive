using Cinechive.Controllers;
using Cinechive.Data;
using Cinechive.Models;
using Cinechive.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;

namespace Cinechive.Areas.Admin.Controllers
{
    /// <summary>Yönetmen CRUD. Filmi olan yönetmen silinemez (FK NO ACTION + uygulama kontrolü).</summary>
    [Area("Admin")]
    [Authorize(Roles = "Admin")]
    public class DirectorsController : BaseController
    {
        private readonly DirectorRepository _directors;

        public DirectorsController(DirectorRepository directors)
        {
            _directors = directors;
        }

        public async Task<IActionResult> Index(string? q, string? sort)
        {
            return View(new DirectorIndexViewModel
            {
                Q = q,
                Sort = sort,
                Items = await _directors.GetAllAsync(q, sort)
            });
        }

        [HttpGet]
        public IActionResult Create()
        {
            return View(new Director());
        }

        [HttpPost]
        public async Task<IActionResult> Create(Director model)
        {
            if (ModelState.IsValid && await _directors.ExistsAsync(model.FullName))
            {
                ModelState.AddModelError(nameof(model.FullName), "Bu isimde bir yönetmen zaten kayıtlı.");
            }
            if (!ModelState.IsValid)
            {
                return View(model);
            }
            try
            {
                await _directors.CreateAsync(model);
            }
            catch (SqlException ex)
            {
                ModelState.AddModelError(string.Empty, SqlHelper.ToUserMessage(ex));
                return View(model);
            }
            Success($"{model.FullName} eklendi.");
            return RedirectToAction(nameof(Index));
        }

        [HttpGet]
        public async Task<IActionResult> Edit(int id)
        {
            var director = await _directors.GetByIdAsync(id);
            return director == null ? NotFound() : View(director);
        }

        [HttpPost]
        public async Task<IActionResult> Edit(int id, Director model)
        {
            model.DirectorId = id;
            if (await _directors.GetByIdAsync(id) == null)
            {
                return NotFound();
            }
            if (ModelState.IsValid && await _directors.ExistsAsync(model.FullName, id))
            {
                ModelState.AddModelError(nameof(model.FullName), "Bu isimde başka bir yönetmen kayıtlı.");
            }
            if (!ModelState.IsValid)
            {
                return View(model);
            }
            try
            {
                await _directors.UpdateAsync(model);
            }
            catch (SqlException ex)
            {
                ModelState.AddModelError(string.Empty, SqlHelper.ToUserMessage(ex));
                return View(model);
            }
            Success($"{model.FullName} güncellendi.");
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        public async Task<IActionResult> Delete(int id)
        {
            var director = await _directors.GetByIdAsync(id);
            if (director == null)
            {
                return NotFound();
            }
            // Kullanımdaki kayıt silinemez: önce uygulamada kontrol, DB'de ayrıca FK engeli var
            if (director.FilmCount > 0)
            {
                Error($"{director.FullName} silinemez: bu yönetmene bağlı {director.FilmCount} film var. Önce filmleri silin veya başka yönetmene atayın.");
                return RedirectToAction(nameof(Index));
            }
            try
            {
                await _directors.DeleteAsync(id);
                Success($"{director.FullName} silindi.");
            }
            catch (SqlException ex) when (ex.Number == 547)
            {
                Error($"{director.FullName} silinemez: kayıt filmlerde kullanılıyor.");
            }
            return RedirectToAction(nameof(Index));
        }
    }
}
