using FertErp.Application;
using FertErp.Domain;
using FertErp.Infrastructure;
using FertErp.Infrastructure.Services;
using FertErp.Web.Infra;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FertErp.Web.Controllers;

public record BatchOption(int Id, string Text);
public record AdjustmentModel(List<StockAdjustment> Rows, Dictionary<int, string> BatchText, Dictionary<int, string> UserNames,
    List<Godown> Godowns, List<BatchOption> Batches);
public record HoldModel(List<BatchHold> Rows, Dictionary<int, string> BatchText, List<BatchOption> Batches);

public class StockController(StockService stock, FertDbContext db, WebCurrentUser user) : Controller
{
    private int ShopId => user.ActiveShop.Id;

    private async Task<List<BatchOption>> BatchOptions()
    {
        var products = await db.Products.AsNoTracking().ToDictionaryAsync(p => p.Id, p => p.Name);
        var batches = await db.Batches.AsNoTracking().ToListAsync();
        return batches.Select(b => new BatchOption(b.Id, $"{products[b.ProductId]} / {b.BatchNo}" + (b.ExpiryDate is { } e ? $" (exp {e:dd-MM-yyyy})" : "")))
            .OrderBy(b => b.Text).ToList();
    }

    [Can(Perm.StockAdjust)]
    public async Task<IActionResult> Adjustments()
    {
        var shopId = ShopId;
        var batches = await BatchOptions();
        return View(new AdjustmentModel(await db.StockAdjustments.AsNoTracking().Where(a => a.ShopId == shopId).OrderByDescending(a => a.Id).Take(200).ToListAsync(),
            batches.ToDictionary(b => b.Id, b => b.Text), await db.Users.AsNoTracking().ToDictionaryAsync(u => u.Id, u => u.FullName),
            await db.Godowns.AsNoTracking().Where(g => g.ShopId == shopId && g.IsActive).ToListAsync(), batches));
    }

    [HttpPost, Can(Perm.StockAdjust)]
    public async Task<IActionResult> Create(int godownId, int batchId, AdjustmentReason reason, decimal quantity, string notes, int? targetBatchId, decimal targetQuantity)
    {
        Guard.That(ModelState.IsValid, "Check the numbers on the form.");
        await stock.CreateAdjustmentAsync(ShopId, godownId, batchId, reason, quantity, notes, targetBatchId, targetQuantity);
        TempData["Message"] = "Adjustment sent for approval.";
        return RedirectToAction(nameof(Adjustments));
    }

    [HttpPost, Can(Perm.StockApprove)]
    public async Task<IActionResult> Decide(int id, bool approve)
    {
        await stock.DecideAdjustmentAsync(ShopId, id, approve);
        TempData["Message"] = approve ? "Adjustment approved and posted." : "Adjustment rejected.";
        return RedirectToAction("Index", "Approvals");
    }

    [Can(Perm.BatchHold)]
    public async Task<IActionResult> Holds()
    {
        var shopId = ShopId;
        var batches = await BatchOptions();
        return View(new HoldModel(await db.BatchHolds.AsNoTracking().Where(h => h.ShopId == shopId).OrderByDescending(h => h.Id).Take(200).ToListAsync(),
            batches.ToDictionary(b => b.Id, b => b.Text), batches));
    }

    [HttpPost, Can(Perm.BatchHold)]
    public async Task<IActionResult> PlaceHold(int batchId, HoldType type, string reason)
    {
        await stock.PlaceHoldAsync(ShopId, batchId, type, reason);
        return RedirectToAction(nameof(Holds));
    }

    [HttpPost, Can(Perm.BatchHold)]
    public async Task<IActionResult> ReleaseHold(int id, string note)
    {
        await stock.ReleaseHoldAsync(ShopId, id, note);
        return RedirectToAction(nameof(Holds));
    }

    [HttpPost, Can(Perm.BatchHold)]
    public async Task<IActionResult> QuarantineExpired(string requestKey)
    {
        var result = await stock.QuarantineExpiredAsync(ShopId, requestKey);
        TempData["Message"] = result.DocumentNo;
        return RedirectToAction(nameof(Holds));
    }
}
