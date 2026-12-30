using Cinechive.Data;
using Cinechive.Services;
using Microsoft.AspNetCore.Mvc;

namespace Cinechive.ViewComponents
{
    /// <summary>Üst menüdeki zil: okunmamış bildirim sayısı (tek COUNT sorgusu). Yalnızca giriş yapmışken çizilir.</summary>
    public class NotificationBellViewComponent : ViewComponent
    {
        private readonly NotificationRepository _notifications;

        public NotificationBellViewComponent(NotificationRepository notifications)
        {
            _notifications = notifications;
        }

        public async Task<IViewComponentResult> InvokeAsync()
        {
            int count = 0;
            if (UserClaimsPrincipal.Identity?.IsAuthenticated == true)
            {
                count = await _notifications.GetUnreadCountAsync(UserClaimsPrincipal.GetUserId());
            }
            return View(count);
        }
    }
}
