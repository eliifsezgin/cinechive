using Cinechive.Controllers;
using Cinechive.Data;
using Cinechive.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Cinechive.Areas.Admin.Controllers
{
    /// <summary>İçerik moderasyonu (Öncelik 2): incelemeleri listeleme, metni kaldırma, logu silme.</summary>
    [Area("Admin")]
    [Authorize(Roles = "Admin")]
    public class ReviewsController : BaseController
    {
        private readonly DiaryRepository _diary;

        public ReviewsController(DiaryRepository diary)
        {
            _diary = diary;
        }

        public async Task<IActionResult> Index([FromQuery] ReviewFilter filter)
        {
            filter.PageSize = 15;
            if (filter.Stars is < 0 or > 5)
            {
                filter.Stars = null;
            }
            return View(new ReviewIndexViewModel { Filter = filter, Result = await _diary.SearchReviewsAsync(filter) });
        }

        /// <summary>Uygunsuz inceleme metnini kaldırır; log ve puan korunur.</summary>
        [HttpPost]
        public async Task<IActionResult> RemoveText(int id)
        {
            if (await _diary.RemoveReviewByAdminAsync(id) > 0) Success("İnceleme metni kaldırıldı.");
            else Error("Kayıt bulunamadı.");
            return RedirectToAction(nameof(Index));
        }

        /// <summary>Logu tamamen siler.</summary>
        [HttpPost]
        public async Task<IActionResult> Delete(int id)
        {
            if (await _diary.DeleteByAdminAsync(id) > 0) Success("Log kaydı silindi.");
            else Error("Kayıt bulunamadı.");
            return RedirectToAction(nameof(Index));
        }
    }
}
