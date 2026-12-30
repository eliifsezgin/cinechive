using Cinechive.Data;
using Cinechive.Services;
using Cinechive.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;

namespace Cinechive.Controllers
{
    /// <summary>Profil güncelleme ve şifre değiştirme. Yalnızca oturumdaki kullanıcının kendi hesabı.</summary>
    [Authorize]
    public class ProfileController : BaseController
    {
        private readonly UserRepository _users;
        private readonly PasswordHasher _hasher;

        public ProfileController(UserRepository users, PasswordHasher hasher)
        {
            _users = users;
            _hasher = hasher;
        }

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            var user = await _users.GetByIdAsync(CurrentUserId);
            if (user == null)
            {
                return NotFound();
            }
            return View(new ProfileEditViewModel
            {
                Username = user.Username,
                Email = user.Email,
                FullName = user.FullName,
                Bio = user.Bio,
                AvatarUrl = user.AvatarUrl
            });
        }

        [HttpPost]
        public async Task<IActionResult> Index(ProfileEditViewModel model)
        {
            model.Username = User.GetUsername();
            if (ModelState.IsValid && await _users.EmailExistsAsync(model.Email, CurrentUserId))
            {
                ModelState.AddModelError(nameof(model.Email), "Bu e-posta adresi başka bir hesapta kayıtlı.");
            }
            if (!ModelState.IsValid)
            {
                return View(model);
            }
            try
            {
                await _users.UpdateProfileAsync(CurrentUserId, model.Email, model.FullName, model.Bio, model.AvatarUrl);
            }
            catch (SqlException ex)
            {
                ModelState.AddModelError(string.Empty, SqlHelper.ToUserMessage(ex));
                return View(model);
            }
            Success("Profil bilgileriniz güncellendi.");
            return RedirectToAction(nameof(Index));
        }

        [HttpGet]
        public IActionResult ChangePassword()
        {
            return View(new ChangePasswordViewModel());
        }

        [HttpPost]
        public async Task<IActionResult> ChangePassword(ChangePasswordViewModel model)
        {
            if (!ModelState.IsValid)
            {
                return View(model);
            }
            var user = await _users.GetByIdAsync(CurrentUserId);
            if (user == null)
            {
                return NotFound();
            }
            // Eski şifre doğrulanmadan değişiklik yapılmaz
            if (!_hasher.VerifyPassword(model.CurrentPassword, user.PasswordHash, user.PasswordSalt))
            {
                ModelState.AddModelError(nameof(model.CurrentPassword), "Mevcut şifre hatalı.");
                return View(model);
            }
            if (model.CurrentPassword == model.NewPassword)
            {
                ModelState.AddModelError(nameof(model.NewPassword), "Yeni şifre mevcut şifreyle aynı olamaz.");
                return View(model);
            }
            var (hash, salt) = _hasher.HashPassword(model.NewPassword);
            await _users.UpdatePasswordAsync(CurrentUserId, hash, salt);
            Success("Şifreniz başarıyla değiştirildi.");
            return RedirectToAction(nameof(Index));
        }
    }
}
