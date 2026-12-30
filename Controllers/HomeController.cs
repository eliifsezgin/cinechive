using System.Diagnostics;
using Cinechive.Data;
using Cinechive.Models;
using Cinechive.Services;
using Cinechive.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Cinechive.Controllers
{
    /// <summary>Ana sayfa (ziyaretçiye tanıtım, üyeye kişisel sayfa) ve hata sayfaları.</summary>
    [AllowAnonymous]
    [IgnoreAntiforgeryToken] // hata sayfaları POST isteğinden yeniden çalıştırılabilir; form işlemi yoktur
    public class HomeController : BaseController
    {
        private readonly FilmRepository _films;
        private readonly ListRepository _lists;

        public HomeController(FilmRepository films, ListRepository lists)
        {
            _films = films;
            _lists = lists;
        }

        public async Task<IActionResult> Index([FromServices] UserRepository users, [FromServices] StatsRepository stats,
            [FromServices] SocialRepository social, [FromServices] PartyRepository parties,
            [FromServices] MemoryRepository memories, [FromServices] RecommendationRepository recs)
        {
            var user = User.Identity?.IsAuthenticated == true ? await users.GetByIdAsync(CurrentUserId) : null;
            if (user != null)
            {
                return View("Member", new MemberHomeViewModel
                {
                    FirstName = user.FullName.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? user.Username,
                    Stats = await stats.GetUserStatsAsync(user.UserId),
                    OnThisDay = await memories.GetOnThisDayAsync(user.UserId, DateTime.Today, 2),
                    Parties = (await parties.GetForUserAsync(user.UserId))
                        .Where(p => !p.IsPast && p.MyReply != PartyReply.Declined)
                        .OrderBy(p => p.MyReply).ThenBy(p => p.EventDate).Take(2).ToList(),
                    Picks = await recs.GetCandidatesAsync(new TonightCriteria { UserId = user.UserId }, 3),
                    Feed = (await social.GetFeedAsync(user.UserId, 1, 4)).Items.ToList(),
                    PublicLists = await _lists.GetPublicAsync(3)
                });
            }

            ViewBag.PublicLists = await _lists.GetPublicAsync(4);
            ViewBag.Mosaic = (await _films.GetRandomPosterUrlsAsync(24))
                .Select(UiFormat.SafePosterUrl).Where(u => u != null).ToList();
            ViewBag.Totals = await _films.GetSiteTotalsAsync();
            var popular = await _films.GetPopularAsync(8);
            return View(popular);
        }

        /// <summary>Eski "Panelim" adresi: ana sayfayla birleştirildi.</summary>
        [HttpGet("/Dashboard")]
        public IActionResult OldDashboard() => RedirectToAction(nameof(Index));

        /// <summary>Yakalanmamış hatalar (UseExceptionHandler). Teknik detay gösterilmez.</summary>
        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult Error()
        {
            Response.StatusCode = 500;
            return View("Error", new ErrorViewModel { StatusCode = 500, RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
        }

        /// <summary>403 / 404 / diğer durum kodları için özel sayfa.</summary>
        [Route("Home/StatusCode")]
        public IActionResult StatusCodePage(int code)
        {
            Response.StatusCode = code;
            return View("StatusCode", new ErrorViewModel { StatusCode = code, RequestId = HttpContext.TraceIdentifier });
        }
    }
}
