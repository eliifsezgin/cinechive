using Cinechive.Data;
using Cinechive.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Cinechive.Controllers
{
    /// <summary>Herkese açık profil sayfası: /u/{username} (Öncelik 2).</summary>
    [AllowAnonymous]
    public class MembersController : BaseController
    {
        private readonly UserRepository _users;
        private readonly StatsRepository _stats;
        private readonly DiaryRepository _diary;
        private readonly ListRepository _lists;
        private readonly LikeRepository _likes;
        private readonly SocialRepository _social;
        private readonly InsightRepository _insights;

        public MembersController(UserRepository users, StatsRepository stats, DiaryRepository diary, ListRepository lists, LikeRepository likes,
            SocialRepository social, InsightRepository insights)
        {
            _insights = insights;
            _users = users;
            _stats = stats;
            _diary = diary;
            _lists = lists;
            _likes = likes;
            _social = social;
        }

        public async Task<IActionResult> Profile(string username)
        {
            var user = await _users.GetByUsernameAsync(username);
            // Pasif hesapların profili gösterilmez
            if (user == null || !user.IsActive)
            {
                return NotFound();
            }
            bool isAuth = User.Identity?.IsAuthenticated == true;
            var counts = await _social.GetFollowCountsAsync(user.UserId);
            var vm = new MemberProfileViewModel
            {
                User = user,
                Stats = await _stats.GetUserStatsAsync(user.UserId),
                RecentLogs = await _diary.GetRecentForUserAsync(user.UserId, 6),
                PublicLists = await _lists.GetForUserAsync(user.UserId, onlyPublic: true),
                LikedFilms = (await _likes.GetForUserAsync(user.UserId, 1, 8)).Items,
                IsOwnProfile = isAuth && CurrentUserId == user.UserId,
                FollowerCount = counts.Followers,
                FollowingCount = counts.Following,
                Badges = InsightRepository.BuildBadges(await _insights.GetBadgeMetricsAsync(user.UserId)).Where(b => b.Earned).ToList(),
                IsFollowing = isAuth && CurrentUserId != user.UserId && await _social.IsFollowingAsync(CurrentUserId, user.UserId)
            };
            return View(vm);
        }
    }
}
