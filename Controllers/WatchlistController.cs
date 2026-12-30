using Cinechive.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;

namespace Cinechive.Controllers
{
    /// <summary>İzlenecekler listesi. Tüm işlemler oturumdaki kullanıcının UserId'si ile yapılır.</summary>
    [Authorize]
    public class WatchlistController : BaseController
    {
        private readonly WatchlistRepository _watchlist;
        private readonly FilmRepository _films;

        public WatchlistController(WatchlistRepository watchlist, FilmRepository films)
        {
            _watchlist = watchlist;
            _films = films;
        }

        public async Task<IActionResult> Index(int page = 1)
        {
            return View(await _watchlist.GetForUserAsync(CurrentUserId, page, 12));
        }

        [HttpPost]
        public async Task<IActionResult> Add(int filmId, string? returnUrl)
        {
            var film = await _films.GetByIdAsync(filmId);
            if (film == null)
            {
                return NotFound();
            }
            try
            {
                bool added = await _watchlist.AddAsync(CurrentUserId, filmId);
                if (added) Success($"\"{film.Title}\" izleneceklere eklendi.");
                else Error($"\"{film.Title}\" zaten izlenecekler listenizde.");
            }
            catch (SqlException ex) when (SqlHelper.IsDuplicate(ex))
            {
                Error($"\"{film.Title}\" zaten izlenecekler listenizde.");
            }
            return RedirectBack(returnUrl, filmId);
        }

        [HttpPost]
        public async Task<IActionResult> Remove(int filmId, string? returnUrl)
        {
            int affected = await _watchlist.RemoveAsync(CurrentUserId, filmId);
            if (affected > 0) Success("Film izleneceklerden çıkarıldı.");
            else Error("Film izlenecekler listenizde bulunamadı.");
            return RedirectBack(returnUrl, filmId);
        }

        private IActionResult RedirectBack(string? returnUrl, int filmId)
        {
            if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl))
            {
                return LocalRedirect(returnUrl);
            }
            return RedirectToAction("Details", "Films", new { id = filmId });
        }
    }
}
