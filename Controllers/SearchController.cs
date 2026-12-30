using Cinechive.Data;
using Cinechive.Services;
using Cinechive.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Cinechive.Controllers
{
    /// <summary>
    /// Site geneli arama: sonuç sayfası (/Search?q=...) ve üst menüdeki anlık öneri kutusu için JSON (/Search/Suggest?q=...).
    /// Herkese açık; üyelerde yalnızca kullanıcı adı ve ad soyad aranır/gösterilir (e-posta asla).
    /// </summary>
    [AllowAnonymous]
    public class SearchController : BaseController
    {
        private const int MaxQueryLength = 100;
        private readonly SearchRepository _search;

        public SearchController(SearchRepository search)
        {
            _search = search;
        }

        public async Task<IActionResult> Index(string? q)
        {
            string query = Clean(q);
            var vm = new SearchViewModel { Query = query, Tokens = SqlHelper.SearchTokens(query) };
            if (vm.Tokens.Count == 0)
            {
                vm.TooShort = query.Length > 0;
                return View(vm);
            }
            vm.Films = await _search.SearchFilmsAsync(query, vm.Tokens, 40);
            vm.Directors = await _search.SearchDirectorsAsync(query, vm.Tokens, 12);
            vm.Members = await _search.SearchMembersAsync(query, vm.Tokens, 12);
            vm.Genres = await _search.SearchGenresAsync(query, 6);
            return View(vm);
        }

        /// <summary>Anlık öneriler: en az 2 karakter; küçük ve hızlı sonuç kümesi.</summary>
        [HttpGet]
        public async Task<IActionResult> Suggest(string? q)
        {
            string query = Clean(q);
            var tokens = SqlHelper.SearchTokens(query);
            if (SqlHelper.Fold(query).Length < 2 || tokens.Count == 0)
            {
                return Json(new { films = Array.Empty<object>(), directors = Array.Empty<object>(), members = Array.Empty<object>(), genres = Array.Empty<object>() });
            }

            var films = await _search.SearchFilmsAsync(query, tokens, 6);
            var directors = await _search.SearchDirectorsAsync(query, tokens, 3);
            var members = await _search.SearchMembersAsync(query, tokens, 3);
            var genres = await _search.SearchGenresAsync(query, 3);

            return Json(new
            {
                films = films.Select(f => new
                {
                    id = f.FilmId,
                    url = Url.Action("Details", "Films", new { id = f.FilmId }),
                    title = f.Title,
                    year = f.ReleaseYear,
                    sub = f.DirectorName,
                    poster = UiFormat.SafePosterUrl(f.PosterUrl)
                }),
                directors = directors.Select(d => new
                {
                    url = Url.Action("Index", "Films", new { directorId = d.DirectorId }),
                    title = d.FullName,
                    sub = $"{d.FilmCount} film"
                }),
                members = members.Select(m => new
                {
                    url = Url.Action("Profile", "Members", new { username = m.Username }),
                    title = m.FullName,
                    sub = "@" + m.Username,
                    initials = UiFormat.Initials(m.FullName)
                }),
                genres = genres.Select(g => new
                {
                    url = Url.Action("Index", "Films", new { genreId = g.GenreId }),
                    title = g.Name,
                    sub = $"{g.FilmCount} film"
                })
            });
        }

        private static string Clean(string? q)
        {
            string s = (q ?? string.Empty).Trim();
            return s.Length > MaxQueryLength ? s[..MaxQueryLength] : s;
        }
    }
}
