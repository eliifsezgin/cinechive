using Cinechive.Data;
using Cinechive.Services;
using Cinechive.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;

namespace Cinechive.Controllers
{
    /// <summary>
    /// Sosyal özellikler: akış, takip et / bırak, log detayı, log beğenisi ve yorumlar.
    /// Varsayılan [Authorize]; herkese açık sayfalar [AllowAnonymous] ile işaretlidir.
    /// </summary>
    [Authorize]
    public class SocialController : BaseController
    {
        private const int FeedPageSize = 10;

        private readonly SocialRepository _social;
        private readonly UserRepository _users;

        public SocialController(SocialRepository social, UserRepository users)
        {
            _social = social;
            _users = users;
        }

        // GET /Social/Feed — takip edilenlerin son logları
        public async Task<IActionResult> Feed(int page = 1)
        {
            var counts = await _social.GetFollowCountsAsync(CurrentUserId);
            var vm = new FeedViewModel
            {
                Feed = await _social.GetFeedAsync(CurrentUserId, page, FeedPageSize),
                Suggestions = await _social.GetSuggestionsAsync(CurrentUserId, 5),
                FollowingCount = counts.Following
            };
            return View(vm);
        }

        // ------------------------------------------------------------ Takip

        [HttpPost]
        public async Task<IActionResult> Follow(string username, string? returnUrl)
        {
            var target = await _users.GetByUsernameAsync(username ?? "");
            if (target == null || !target.IsActive)
            {
                return NotFound();
            }
            if (target.UserId == CurrentUserId)
            {
                Error("Kendinizi takip edemezsiniz.");
            }
            else
            {
                try
                {
                    if (await _social.FollowAsync(CurrentUserId, target.UserId)) Success($"@{target.Username} takip ediliyor.");
                    else Error($"@{target.Username} zaten takip ediliyor.");
                }
                catch (SqlException ex) when (SqlHelper.IsDuplicate(ex))
                {
                    Error($"@{target.Username} zaten takip ediliyor.");
                }
            }
            return RedirectBack(returnUrl, target.Username);
        }

        [HttpPost]
        public async Task<IActionResult> Unfollow(string username, string? returnUrl)
        {
            var target = await _users.GetByUsernameAsync(username ?? "");
            if (target == null)
            {
                return NotFound();
            }
            if (await _social.UnfollowAsync(CurrentUserId, target.UserId) > 0) Success($"@{target.Username} takipten çıkarıldı.");
            else Error($"@{target.Username} zaten takip edilmiyor.");
            return RedirectBack(returnUrl, target.Username);
        }

        // GET /Social/Followers?username=sng  ve  /Social/Following?username=sng
        [AllowAnonymous]
        public Task<IActionResult> Followers(string username) => FollowList(username, true);

        [AllowAnonymous]
        public Task<IActionResult> Following(string username) => FollowList(username, false);

        private async Task<IActionResult> FollowList(string username, bool followers)
        {
            var user = await _users.GetByUsernameAsync(username ?? "");
            if (user == null || !user.IsActive)
            {
                return NotFound();
            }
            var vm = new FollowListViewModel
            {
                User = user,
                ShowFollowers = followers,
                Users = await _social.GetFollowListAsync(user.UserId, followers)
            };
            return View("FollowList", vm);
        }

        // ------------------------------------------------------------ Log detayı

        // GET /Social/Log/5 — herkese açık log sayfası
        [AllowAnonymous]
        public async Task<IActionResult> Log(int id)
        {
            var vm = await BuildLogVm(id);
            return vm == null ? NotFound() : View(vm);
        }

        private async Task<LogDetailViewModel?> BuildLogVm(int id)
        {
            var log = await _social.GetLogAsync(id);
            if (log == null)
            {
                return null;
            }
            bool isAuth = User.Identity?.IsAuthenticated == true;
            return new LogDetailViewModel
            {
                Log = log,
                IsOwner = isAuth && log.UserId == CurrentUserId,
                IsLiked = isAuth && await _social.IsLogLikedAsync(CurrentUserId, id),
                Comments = await _social.GetCommentsAsync(id)
            };
        }

        [HttpPost]
        public async Task<IActionResult> LikeLog(int id, string? returnUrl)
        {
            if (await _social.GetLogAsync(id) == null)
            {
                return NotFound();
            }
            try
            {
                if (await _social.LikeLogAsync(CurrentUserId, id)) Success("İnceleme beğenildi.");
                else Error("Bu incelemeyi zaten beğendiniz.");
            }
            catch (SqlException ex) when (SqlHelper.IsDuplicate(ex))
            {
                Error("Bu incelemeyi zaten beğendiniz.");
            }
            return RedirectToLog(returnUrl, id);
        }

        [HttpPost]
        public async Task<IActionResult> UnlikeLog(int id, string? returnUrl)
        {
            if (await _social.UnlikeLogAsync(CurrentUserId, id) > 0) Success("Beğeni geri alındı.");
            else Error("Bu incelemeyi beğenmemiştiniz.");
            return RedirectToLog(returnUrl, id);
        }

        // ------------------------------------------------------------ Yorumlar

        [HttpPost]
        public async Task<IActionResult> AddComment(int id, [Bind(Prefix = "NewComment")] CommentInput input)
        {
            string text = (input.Text ?? "").Trim();
            if (text.Length == 0)
            {
                ModelState.AddModelError("NewComment.Text", "Yorum boş olamaz.");
            }
            if (!ModelState.IsValid)
            {
                var vm = await BuildLogVm(id);
                if (vm == null) return NotFound();
                vm.NewComment = input;
                return View("Log", vm);
            }
            if (await _social.GetLogAsync(id) == null)
            {
                return NotFound();
            }
            int commentId = await _social.AddCommentAsync(id, CurrentUserId, text);
            if (commentId > 0) Success("Yorumun eklendi.");
            else Error("Bu yorum az önce gönderildi.");
            return Redirect(Url.Action("Log", new { id }) + "#yorumlar");
        }

        [HttpPost]
        public async Task<IActionResult> DeleteComment(int commentId)
        {
            int logId = await _social.GetCommentLogIdAsync(commentId);
            if (logId == 0)
            {
                return NotFound();
            }
            int affected = await _social.DeleteCommentAsync(commentId, CurrentUserId, User.IsAdmin());
            if (affected > 0) Success("Yorum silindi.");
            else Error("Bu yorumu silme yetkiniz yok.");
            return Redirect(Url.Action("Log", new { id = logId }) + "#yorumlar");
        }

        // ------------------------------------------------------------ Yardımcılar

        private IActionResult RedirectBack(string? returnUrl, string username)
        {
            if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl))
            {
                return LocalRedirect(returnUrl);
            }
            return RedirectToAction("Profile", "Members", new { username });
        }

        private IActionResult RedirectToLog(string? returnUrl, int id)
        {
            if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl))
            {
                return LocalRedirect(returnUrl);
            }
            return RedirectToAction("Log", new { id });
        }
    }
}
