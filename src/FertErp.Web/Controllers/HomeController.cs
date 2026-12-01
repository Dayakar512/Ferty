using FertErp.Application;
using FertErp.Infrastructure;
using FertErp.Infrastructure.Services;
using FertErp.Web.Infra;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FertErp.Web.Controllers;

public class HomeController(OperationsService operations, FertDbContext db, WebCurrentUser user) : Controller
{
    [Can(Perm.Dashboard)]
    public async Task<IActionResult> Index() => View(await operations.DashboardAsync(user.ActiveShop.Id));

    [HttpPost, Can(Perm.Dashboard)]
    public async Task<IActionResult> Dismiss(int id)
    {
        var shop = user.ActiveShop.Id;
        var alert = await db.Notifications.FirstOrDefaultAsync(n => n.Id == id && n.ShopId == shop);
        if (alert is not null) { alert.IsRead = true; await db.SaveChangesAsync(); }
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, Can(Perm.SettingsEdit)]
    public async Task<IActionResult> CheckAlerts()
    {
        TempData["Message"] = $"{await operations.RaiseAlertsAsync()} new alerts.";
        return RedirectToAction(nameof(Index));
    }

    [AllowAnonymous] public IActionResult Error() => View();
}
