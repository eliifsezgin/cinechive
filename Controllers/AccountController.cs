using System.Security.Claims;
using Cinechive.Data;
using Cinechive.Services;
using Cinechive.ViewModels;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;

namespace Cinechive.Controllers
{
    /// <summary>Kayıt, giriş, çıkış ve yetkisiz erişim sayfası.</summary>
    public class AccountController : BaseController
    {
        private readonly UserRepository _users;
        private readonly PasswordHasher _hasher;

        public AccountController(UserRepository users, PasswordHasher hasher)
        {
            _users = users;
            _hasher = hasher;
        }

        [HttpGet]
        [AllowAnonymous]
        public IActionResult Register()
        {
            if (User.Identity?.IsAuthenticated == true)
            {
                return RedirectToAction("Index", "Home");
            }
            return View(new RegisterViewModel());
        }

        [HttpPost]
        [AllowAnonymous]
        public async Task<IActionResult> Register(RegisterViewModel model)
        {
            if (!ModelState.IsValid)
            {
                return View(model);
            }

            // Mükerrer kontrolü uygulamada (DB'de ayrıca UNIQUE kısıt var)
            if (await _users.UsernameExistsAsync(model.Username))
            {
                ModelState.AddModelError(nameof(model.Username), "Bu kullanıcı adı zaten kullanılıyor.");
            }
            if (await _users.EmailExistsAsync(model.Email))
            {
                ModelState.AddModelError(nameof(model.Email), "Bu e-posta adresiyle kayıtlı bir hesap zaten var.");
            }
            if (!ModelState.IsValid)
            {
                Error("Kayıt tamamlanamadı. Lütfen işaretli alanları kontrol edin.");
                return View(model);
            }

            try
            {
                var (hash, salt) = _hasher.HashPassword(model.Password);
                await _users.CreateAsync(model.Username, model.Email, model.FullName, hash, salt);
            }
            catch (SqlException ex)
            {
                // Aynı anda iki kayıt gibi yarış durumlarında UNIQUE ihlali burada yakalanır
                ModelState.AddModelError(string.Empty, SqlHelper.ToUserMessage(ex));
                return View(model);
            }

            Success("Kaydınız oluşturuldu. Şimdi giriş yapabilirsiniz.");
            return RedirectToAction(nameof(Login));
        }

        [HttpGet]
        [AllowAnonymous]
        public IActionResult Login(string? returnUrl = null)
        {
            if (User.Identity?.IsAuthenticated == true)
            {
                return RedirectToAction("Index", "Home");
            }
            return View(new LoginViewModel { ReturnUrl = returnUrl });
        }

        [HttpPost]
        [AllowAnonymous]
        public async Task<IActionResult> Login(LoginViewModel model)
        {
            if (!ModelState.IsValid)
            {
                return View(model);
            }

            var user = await _users.GetByUsernameOrEmailAsync(model.UsernameOrEmail);

            // Hesap yok / şifre yanlış / hesap pasif: hepsinde AYNI genel mesaj (hesabın varlığı belli edilmez)
            bool valid = user != null
                         && user.IsActive
                         && _hasher.VerifyPassword(model.Password, user.PasswordHash, user.PasswordSalt);
            if (!valid || user == null)
            {
                ModelState.AddModelError(string.Empty, "Kullanıcı adı/e-posta veya şifre hatalı ya da hesap kullanıma kapalı.");
                return View(model);
            }

            // Claims: UserId, Username, Role
            var claims = new List<Claim>
            {
                new Claim(ClaimTypes.NameIdentifier, user.UserId.ToString()),
                new Claim(ClaimTypes.Name, user.Username),
                new Claim(ClaimTypes.Role, user.RoleName)
            };
            var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
            var properties = new AuthenticationProperties
            {
                IsPersistent = model.RememberMe,
                AllowRefresh = true
            };
            await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity), properties);
            await _users.UpdateLastLoginAsync(user.UserId);

            TempData["Success"] = $"Hoş geldin, {user.FullName}!";

            // returnUrl yalnızca site içi bir adresse kullanılır (open redirect koruması)
            if (!string.IsNullOrEmpty(model.ReturnUrl) && Url.IsLocalUrl(model.ReturnUrl))
            {
                return LocalRedirect(model.ReturnUrl);
            }

            // Rol bazlı yönlendirme
            return user.IsAdmin
                ? RedirectToAction("Index", "Dashboard", new { area = "Admin" })
                : RedirectToAction("Index", "Home");
        }

        /// <summary>Çıkış yalnızca POST + antiforgery ile yapılır.</summary>
        [HttpPost]
        [Authorize]
        public async Task<IActionResult> Logout()
        {
            await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            Success("Oturumunuz kapatıldı.");
            return RedirectToAction("Index", "Home");
        }

        [HttpGet]
        [AllowAnonymous]
        public IActionResult AccessDenied(string? returnUrl = null)
        {
            Response.StatusCode = 403;
            ViewBag.ReturnUrl = returnUrl;
            return View();
        }
    }
}
