using Cinechive.Services;
using Microsoft.AspNetCore.Mvc;

namespace Cinechive.Controllers
{
    /// <summary>Ortak yardımcılar: oturumdaki kullanıcı kimliği ve TempData bildirimleri.</summary>
    public abstract class BaseController : Controller
    {
        /// <summary>Cookie'deki UserId. Yetki kararları ve "WHERE UserId=@currentUserId" için kullanılır.</summary>
        protected int CurrentUserId => User.GetUserId();

        protected void Success(string message) => TempData["Success"] = message;

        protected void Error(string message) => TempData["Error"] = message;
    }
}
