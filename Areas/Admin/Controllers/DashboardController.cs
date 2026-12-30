using Cinechive.Controllers;
using Cinechive.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Cinechive.Areas.Admin.Controllers
{
    /// <summary>Yönetim paneli ana sayfası. Controller seviyesinde yalnızca Admin rolü.</summary>
    [Area("Admin")]
    [Authorize(Roles = "Admin")]
    public class DashboardController : BaseController
    {
        private readonly StatsRepository _stats;

        public DashboardController(StatsRepository stats)
        {
            _stats = stats;
        }

        public async Task<IActionResult> Index()
        {
            return View(await _stats.GetAdminDashboardAsync());
        }
    }
}
