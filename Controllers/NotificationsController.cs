using Cinechive.Data;
using Cinechive.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Cinechive.Controllers
{
    /// <summary>
    /// Bildirimler sayfası. Sayfa açıldığında listelenen bildirimler "yeni" olarak vurgulanır,
    /// ardından tüm okunmamışlar okundu yapılır (zil sayacı sıfırlanır).
    /// </summary>
    [Authorize]
    public class NotificationsController : BaseController
    {
        private const int PageSize = 20;
        private readonly NotificationRepository _notifications;

        public NotificationsController(NotificationRepository notifications)
        {
            _notifications = notifications;
        }

        public async Task<IActionResult> Index(int page = 1)
        {
            var vm = new NotificationsViewModel
            {
                UnreadCount = await _notifications.GetUnreadCountAsync(CurrentUserId),
                Result = await _notifications.GetPageAsync(CurrentUserId, page, PageSize)
            };
            if (vm.UnreadCount > 0)
            {
                await _notifications.MarkAllReadAsync(CurrentUserId);
            }
            return View(vm);
        }

        /// <summary>Okunmuş bildirimleri temizler.</summary>
        [HttpPost]
        public async Task<IActionResult> ClearRead()
        {
            int deleted = await _notifications.DeleteReadAsync(CurrentUserId);
            if (deleted > 0)
            {
                Success($"{deleted} bildirim temizlendi.");
            }
            else
            {
                Error("Temizlenecek bildirim yok.");
            }
            return RedirectToAction(nameof(Index));
        }
    }
}
