using Cinechive.Data;
using Cinechive.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Cinechive.Controllers
{
    /// <summary>
    /// Zevk eşleşmesi. /Match → takip ettiklerinle uyum yüzdeleri; /Match/With/{username} → ayrıntılı karşılaştırma.
    /// Pasif hesaplar ve kişinin kendisiyle karşılaştırma yapılmaz.
    /// </summary>
    [Authorize]
    public class MatchController : BaseController
    {
        private readonly MatchRepository _match;
        private readonly UserRepository _users;
        private readonly SocialRepository _social;

        public MatchController(MatchRepository match, UserRepository users, SocialRepository social)
        {
            _match = match;
            _users = users;
            _social = social;
        }

        public async Task<IActionResult> Index()
        {
            int me = CurrentUserId;
            var mine = await _match.GetGenreCountsAsync(me);
            var items = new List<MatchListItem>();
            foreach (var (userId, username, fullName) in await _match.GetFolloweesAsync(me))
            {
                var common = await _match.GetCommonFilmsAsync(me, userId);
                var theirs = await _match.GetGenreCountsAsync(userId);
                items.Add(new MatchListItem
                {
                    Username = username,
                    FullName = fullName,
                    CommonCount = common.Count,
                    Score = MatchRepository.Calculate(common, mine, theirs)
                });
            }
            ViewBag.HasOwnLogs = mine.Count > 0;
            return View(items.OrderByDescending(i => i.Score.Percent ?? -1).ThenBy(i => i.Username).ToList());
        }

        public async Task<IActionResult> With(string username)
        {
            var other = string.IsNullOrWhiteSpace(username) ? null : await _users.GetByUsernameAsync(username);
            if (other == null || !other.IsActive)
            {
                return NotFound();
            }
            int me = CurrentUserId;
            if (other.UserId == me)
            {
                Error("Kendinle eşleşme yapamazsın; bir arkadaşını seç.");
                return RedirectToAction(nameof(Index));
            }

            var common = await _match.GetCommonFilmsAsync(me, other.UserId);
            var mine = await _match.GetGenreCountsAsync(me);
            var theirs = await _match.GetGenreCountsAsync(other.UserId);
            var vm = new MatchViewModel
            {
                MyUsername = Cinechive.Services.ClaimsPrincipalExtensions.GetUsername(User),
                Other = other,
                Score = MatchRepository.Calculate(common, mine, theirs),
                CommonFilms = common,
                // İkisinin de en çok izlediği 5 tür arasında ortak olanlar
                SharedGenres = mine.OrderByDescending(kv => kv.Value).Take(5).Select(kv => kv.Key)
                    .Intersect(theirs.OrderByDescending(kv => kv.Value).Take(5).Select(kv => kv.Key)).ToList(),
                SharedWatchlist = await _match.GetSharedWatchlistAsync(me, other.UserId),
                Suggestions = await _match.GetJointSuggestionsAsync(me, other.UserId, 6),
                IsFollowing = await _social.IsFollowingAsync(me, other.UserId)
            };
            if (common.Count >= 2)
            {
                vm.BiggestAgreement = common.OrderBy(c => c.Diff).ThenByDescending(c => c.MyRating + c.TheirRating).First();
                var worst = common.OrderByDescending(c => c.Diff).First();
                vm.BiggestDisagreement = worst.Diff >= 1 ? worst : null;
            }
            return View(vm);
        }
    }
}
