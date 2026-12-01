using FertErp.Application;
using FertErp.Domain;
using FertErp.Infrastructure;
using FertErp.Infrastructure.Services;
using FertErp.Web.Infra;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FertErp.Web.Controllers;

public record ApprovalQueueModel(List<ApprovalRequest> Requests, List<StockAdjustment> Adjustments, List<DayClose> DayCloses,
    Dictionary<int, string> UserNames, Dictionary<int, string> BatchText);

public class ApprovalsController(ApprovalService approvals, FertDbContext db, WebCurrentUser user) : Controller
{
    [Can(Perm.Approve)]
    public async Task<IActionResult> Index()
    {
        var shopId = user.ActiveShop.Id;
        var adjustments = await db.StockAdjustments.AsNoTracking().Where(a => a.ShopId == shopId && a.Status == WorkflowStatus.Pending).ToListAsync();
        var ids = adjustments.Select(a => a.BatchId).ToList();
        var batches = await db.Batches.AsNoTracking().Where(b => ids.Contains(b.Id)).ToDictionaryAsync(b => b.Id, b => b.BatchNo);
        return View(new ApprovalQueueModel(
            await db.ApprovalRequests.AsNoTracking().Where(a => a.ShopId == shopId && a.Status == WorkflowStatus.Pending).OrderBy(a => a.Id).ToListAsync(),
            adjustments,
            await db.DayCloses.AsNoTracking().Where(d => d.ShopId == shopId && d.Status == DayCloseStatus.Submitted).ToListAsync(),
            await db.Users.AsNoTracking().ToDictionaryAsync(u => u.Id, u => u.FullName), batches));
    }

    [HttpPost, Can(Perm.Approve)]
    public async Task<IActionResult> Decide(int id, bool approve, string? note)
    {
        await approvals.DecideAsync(user.ActiveShop.Id, id, approve, note);
        TempData["Message"] = approve ? "Approved." : "Rejected.";
        return RedirectToAction(nameof(Index));
    }
}
