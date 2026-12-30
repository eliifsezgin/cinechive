using Cinechive.Controllers;
using Cinechive.Data;
using Cinechive.Models;
using Cinechive.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;

namespace Cinechive.Areas.Admin.Controllers
{
    /// <summary>
    /// Kullanıcı yönetimi. Kurallar: admin kendi hesabını silemez / pasifleştiremez / rolünü düşüremez;
    /// son aktif admin silinemez, pasifleştirilemez, rolü düşürülemez.
    /// </summary>
    [Area("Admin")]
    [Authorize(Roles = "Admin")]
    public class UsersController : BaseController
    {
        private readonly UserRepository _users;
        private readonly StatsRepository _stats;
        private readonly DiaryRepository _diary;

        public UsersController(UserRepository users, StatsRepository stats, DiaryRepository diary)
        {
            _users = users;
            _stats = stats;
            _diary = diary;
        }

        public async Task<IActionResult> Index([FromQuery] UserFilter filter)
        {
            filter.PageSize = 10;
            var vm = new AdminUserIndexViewModel
            {
                Filter = filter,
                Result = await _users.SearchAsync(filter),
                Roles = await _users.GetRolesAsync()
            };
            return View(vm);
        }

        public async Task<IActionResult> Details(int id)
        {
            var user = await _users.GetByIdAsync(id);
            if (user == null)
            {
                return NotFound();
            }
            ViewBag.Roles = await _users.GetRolesAsync();
            return View(new AdminUserDetailViewModel
            {
                User = user,
                Stats = await _stats.GetUserStatsAsync(id),
                RecentLogs = await _diary.GetRecentForUserAsync(id, 10)
            });
        }

        [HttpGet]
        public async Task<IActionResult> Edit(int id)
        {
            var user = await _users.GetByIdAsync(id);
            if (user == null)
            {
                return NotFound();
            }
            return View(new AdminUserEditViewModel
            {
                UserId = user.UserId,
                Username = user.Username,
                Email = user.Email,
                FullName = user.FullName,
                Bio = user.Bio,
                RoleId = user.RoleId,
                IsActive = user.IsActive,
                Roles = await _users.GetRolesAsync()
            });
        }

        [HttpPost]
        public async Task<IActionResult> Edit(int id, AdminUserEditViewModel model)
        {
            var user = await _users.GetByIdAsync(id);
            if (user == null)
            {
                return NotFound();
            }
            model.UserId = id;
            model.Username = user.Username;
            var roles = await _users.GetRolesAsync();
            model.Roles = roles;

            var newRole = roles.FirstOrDefault(r => r.RoleId == model.RoleId);
            if (newRole == null)
            {
                ModelState.AddModelError(nameof(model.RoleId), "Geçersiz rol.");
            }
            if (ModelState.IsValid && await _users.EmailExistsAsync(model.Email, id))
            {
                ModelState.AddModelError(nameof(model.Email), "Bu e-posta başka bir kullanıcıda kayıtlı.");
            }
            if (ModelState.IsValid && newRole != null)
            {
                string? ruleError = await CheckAdminRulesAsync(user, newRole.RoleName == "Admin", model.IsActive);
                if (ruleError != null)
                {
                    ModelState.AddModelError(string.Empty, ruleError);
                }
            }
            if (!ModelState.IsValid)
            {
                return View(model);
            }

            try
            {
                await _users.UpdateByAdminAsync(id, model.Email, model.FullName, model.Bio, model.RoleId!.Value, model.IsActive);
            }
            catch (SqlException ex)
            {
                ModelState.AddModelError(string.Empty, SqlHelper.ToUserMessage(ex));
                return View(model);
            }
            Success($"{user.Username} kullanıcısı güncellendi.");
            return RedirectToAction(nameof(Details), new { id });
        }

        /// <summary>Aktif/pasif durumunu tersine çevirir (POST + antiforgery).</summary>
        [HttpPost]
        public async Task<IActionResult> ToggleActive(int id)
        {
            var user = await _users.GetByIdAsync(id);
            if (user == null)
            {
                return NotFound();
            }
            bool newState = !user.IsActive;
            string? ruleError = await CheckAdminRulesAsync(user, user.IsAdmin, newState);
            if (ruleError != null)
            {
                Error(ruleError);
            }
            else
            {
                await _users.SetActiveAsync(id, newState);
                Success(newState
                    ? $"{user.Username} aktifleştirildi."
                    : $"{user.Username} pasifleştirildi. Açık oturumu bir sonraki istekte sonlanacak.");
            }
            return RedirectToAction(nameof(Index));
        }

        /// <summary>Rol değiştirme (listeden hızlı işlem).</summary>
        [HttpPost]
        public async Task<IActionResult> ChangeRole(int id, int roleId)
        {
            var user = await _users.GetByIdAsync(id);
            var role = (await _users.GetRolesAsync()).FirstOrDefault(r => r.RoleId == roleId);
            if (user == null || role == null)
            {
                return NotFound();
            }
            string? ruleError = await CheckAdminRulesAsync(user, role.RoleName == "Admin", user.IsActive);
            if (ruleError != null)
            {
                Error(ruleError);
            }
            else
            {
                await _users.SetRoleAsync(id, roleId);
                Success($"{user.Username} kullanıcısının rolü '{role.RoleName}' yapıldı.");
            }
            return RedirectToAction(nameof(Details), new { id });
        }

        /// <summary>Kullanıcı silme (modal onaylı, POST). Kullanıcının logları vb. CASCADE ile silinir.</summary>
        [HttpPost]
        public async Task<IActionResult> Delete(int id)
        {
            var user = await _users.GetByIdAsync(id);
            if (user == null)
            {
                return NotFound();
            }
            if (id == CurrentUserId)
            {
                Error("Kendi hesabınızı silemezsiniz.");
                return RedirectToAction(nameof(Index));
            }
            if (user.IsAdmin && user.IsActive && await _users.CountOtherActiveAdminsAsync(id) == 0)
            {
                Error("Sistemdeki son aktif yönetici silinemez.");
                return RedirectToAction(nameof(Index));
            }
            try
            {
                await _users.DeleteAsync(id);
                Success($"{user.Username} kullanıcısı ve ilişkili kayıtları silindi.");
            }
            catch (SqlException ex)
            {
                Error(SqlHelper.ToUserMessage(ex));
            }
            return RedirectToAction(nameof(Index));
        }

        /// <summary>
        /// Yetki kuralları: kendi hesabını pasifleştirme/rol düşürme yasak; son aktif admin korunur.
        /// Kural ihlali varsa mesaj, yoksa null döner.
        /// </summary>
        private async Task<string?> CheckAdminRulesAsync(User target, bool willBeAdmin, bool willBeActive)
        {
            if (target.UserId == CurrentUserId)
            {
                if (!willBeActive) return "Kendi hesabınızı pasifleştiremezsiniz.";
                if (!willBeAdmin) return "Kendi yönetici rolünüzü düşüremezsiniz.";
            }
            bool losesActiveAdmin = target.IsAdmin && target.IsActive && (!willBeAdmin || !willBeActive);
            if (losesActiveAdmin && await _users.CountOtherActiveAdminsAsync(target.UserId) == 0)
            {
                return "Sistemde en az bir aktif yönetici kalmalıdır. Son aktif yöneticinin rolü düşürülemez veya pasifleştirilemez.";
            }
            return null;
        }
    }
}
