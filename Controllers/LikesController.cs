using Cinechive.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;

namespace Cinechive.Controllers
{
    /// <summary>Beğeniler: beğen / vazgeç ve beğendiklerim sayfası.</summary>
    [Authorize]
    public class LikesController : BaseController
    {
        private readonly LikeRepository _likes;
        private readonly FilmRepository _films;

        public LikesController(LikeRepository likes, FilmRepository films)
        {
            _likes = likes;
            _films = films;
        }

        public async Task<IActionResult> Index(int page = 1)
        {
            return View(await _likes.GetForUserAsync(CurrentUserId, page, 12));
        }

        [HttpPost]
        public async Task<IActionResult> Like(int filmId, string? returnUrl)
        {
            var film = await _films.GetByIdAsync(filmId);
            if (film == null)
            {
                return NotFound();
            }
            try
            {
                if (await _likes.AddAsync(CurrentUserId, filmId)) Success($"\"{film.Title}\" beğenildi.");
                else Error("Bu filmi zaten beğendiniz.");
            }
            catch (SqlException ex) when (SqlHelper.IsDuplicate(ex))
            {
                Error("Bu filmi zaten beğendiniz.");
            }
            return RedirectBack(returnUrl, filmId);
        }

        [HttpPost]
        public async Task<IActionResult> Unlike(int filmId, string? returnUrl)
        {
            int affected = await _likes.RemoveAsync(CurrentUserId, filmId);
            if (affected > 0) Success("Beğeni geri alındı.");
            else Error("Bu film beğendikleriniz arasında değil.");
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
