using Cinechive.Controllers;
using Cinechive.Data;
using Cinechive.Models;
using Cinechive.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;

namespace Cinechive.Areas.Admin.Controllers
{
    /// <summary>Tür CRUD. Bir filmde kullanılan tür silinemez.</summary>
    [Area("Admin")]
    [Authorize(Roles = "Admin")]
    public class GenresController : BaseController
    {
        private readonly GenreRepository _genres;

        public GenresController(GenreRepository genres)
        {
            _genres = genres;
        }

        public async Task<IActionResult> Index(string? q)
        {
            return View(new GenreIndexViewModel { Q = q, Items = await _genres.GetAllAsync(q) });
        }

        [HttpGet]
        public IActionResult Create()
        {
            return View(new Genre());
        }

        [HttpPost]
        public async Task<IActionResult> Create(Genre model)
        {
            if (ModelState.IsValid && await _genres.ExistsAsync(model.GenreName))
            {
                ModelState.AddModelError(nameof(model.GenreName), "Bu tür zaten kayıtlı.");
            }
            if (!ModelState.IsValid)
            {
                return View(model);
            }
            try
            {
                await _genres.CreateAsync(model);
            }
            catch (SqlException ex)
            {
                ModelState.AddModelError(string.Empty, SqlHelper.ToUserMessage(ex));
                return View(model);
            }
            Success($"'{model.GenreName}' türü eklendi.");
            return RedirectToAction(nameof(Index));
        }

        [HttpGet]
        public async Task<IActionResult> Edit(int id)
        {
            var genre = await _genres.GetByIdAsync(id);
            return genre == null ? NotFound() : View(genre);
        }

        [HttpPost]
        public async Task<IActionResult> Edit(int id, Genre model)
        {
            model.GenreId = id;
            if (await _genres.GetByIdAsync(id) == null)
            {
                return NotFound();
            }
            if (ModelState.IsValid && await _genres.ExistsAsync(model.GenreName, id))
            {
                ModelState.AddModelError(nameof(model.GenreName), "Bu isimde başka bir tür kayıtlı.");
            }
            if (!ModelState.IsValid)
            {
                return View(model);
            }
            try
            {
                await _genres.UpdateAsync(model);
            }
            catch (SqlException ex)
            {
                ModelState.AddModelError(string.Empty, SqlHelper.ToUserMessage(ex));
                return View(model);
            }
            Success($"'{model.GenreName}' güncellendi.");
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        public async Task<IActionResult> Delete(int id)
        {
            var genre = await _genres.GetByIdAsync(id);
            if (genre == null)
            {
                return NotFound();
            }
            if (genre.FilmCount > 0)
            {
                Error($"'{genre.GenreName}' silinemez: {genre.FilmCount} filmde kullanılıyor.");
                return RedirectToAction(nameof(Index));
            }
            try
            {
                await _genres.DeleteAsync(id);
                Success($"'{genre.GenreName}' silindi.");
            }
            catch (SqlException ex) when (ex.Number == 547)
            {
                Error($"'{genre.GenreName}' silinemez: filmlerde kullanılıyor.");
            }
            return RedirectToAction(nameof(Index));
        }
    }
}
