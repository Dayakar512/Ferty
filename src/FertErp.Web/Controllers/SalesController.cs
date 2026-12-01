using System.Text.Json;
using FertErp.Application;
using FertErp.Domain;
using FertErp.Infrastructure;
using FertErp.Infrastructure.Services;
using FertErp.Web.Infra;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FertErp.Web.Controllers;

public record BillingModel(Shop Shop, string RequestKey, string? HeldJson, int? ApprovalId, List<HeldBill> Held, List<Godown> Godowns);
public record BillModel(SalesInvoice Bill, Shop Shop, Company Company, Farmer? Farmer, Dictionary<int, Product> Products,
    Dictionary<int, Batch> Batches, PosReference? Pos, List<Licence> Licences, List<SalesReturn> Returns, string Format);
public record BillListModel(List<SalesInvoice> Bills, DateOnly From, DateOnly To, string? Search);

public class SalesController(SalesService sales, ApprovalService approvals, OperationsService operations, FertDbContext db, WebCurrentUser user, IClock clock) : Controller
{
    private int ShopId => user.ActiveShop.Id;

    [Can(Perm.Sale)]
    public async Task<IActionResult> New(int? held)
    {
        var shopId = ShopId;
        var bills = await db.HeldBills.AsNoTracking().Where(h => h.ShopId == shopId).OrderBy(h => h.Id).ToListAsync();
        var chosen = bills.FirstOrDefault(h => h.Id == held);
        int? approvalId = null;
        string? json = null;
        if (chosen is not null)
        {
            var request = JsonSerializer.Deserialize<SaleRequest>(chosen.PayloadJson)!;
            var hash = request.ApprovalHash();
            approvalId = (await db.ApprovalRequests.AsNoTracking().Where(a => a.ShopId == shopId && a.ReferenceId == chosen.Id && a.PayloadHash == hash && a.Status == WorkflowStatus.Approved)
                .OrderByDescending(a => a.Id).FirstOrDefaultAsync())?.Id;
            request.HeldBillId = chosen.Id;
            json = JsonSerializer.Serialize(request, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
        }
        var godowns = await db.Godowns.AsNoTracking().Where(g => g.ShopId == shopId).ToListAsync();
        return View(new BillingModel(user.ActiveShop, Guid.NewGuid().ToString("N"), json, approvalId, bills, godowns));
    }

    [HttpPost, Can(Perm.Sale)]
    public async Task<IActionResult> Post([FromBody] SaleRequest request)
    {
        Guard.That(ModelState.IsValid && request is not null, "The bill has an invalid value. Check quantities, prices and dates.");
        // The shop on screen must still be the selected one.
        Guard.That(request!.ShopId == ShopId, "The selected shop changed. Reload the page.");
        var result = await sales.PostAsync(request);
        return Json(new { id = result.DocumentId, number = result.DocumentNo, duplicate = result.AlreadyPosted });
    }

    public record HoldInput(SaleRequest Bill, string Label, ApprovalType? ApprovalType, string? Reason);

    [HttpPost, Can(Perm.Sale)]
    public async Task<IActionResult> Hold([FromBody] HoldInput input)
    {
        Guard.That(ModelState.IsValid && input?.Bill is not null, "The bill has an invalid value.");
        Guard.That(input!.Bill.ShopId == ShopId, "The selected shop changed. Reload the page.");
        Guard.That(input.ApprovalType is null || !string.IsNullOrWhiteSpace(input.Reason), "Give a reason for the approval.");
        var id = await sales.HoldAsync(input.Bill, input.Label);
        if (input.ApprovalType is ApprovalType type) await approvals.RequestForHeldBillAsync(ShopId, id, type, input.Reason!);
        return Json(new { id });
    }

    [Can(Perm.Sale)]
    public async Task<IActionResult> Index(DateOnly? from, DateOnly? to, string? q)
    {
        var today = IndiaTime.Today(clock.UtcNow);
        var (start, end, shopId, search) = (from ?? today, to ?? today, ShopId, q?.Trim());
        var query = db.SalesInvoices.AsNoTracking().Where(i => i.ShopId == shopId);
        // A bill-number or mobile search ignores the date range.
        query = string.IsNullOrEmpty(search) ? query.Where(i => i.InvoiceDate >= start && i.InvoiceDate <= end)
            : query.Where(i => i.DocNumber == search || i.BuyerMobile == search || i.BuyerName.Contains(search));
        return View(new BillListModel(await query.OrderByDescending(i => i.Id).Take(500).ToListAsync(), start, end, search));
    }

    [Can(Perm.Sale)]
    public async Task<IActionResult> Details(int id) => await Bill(id, "") is { } model ? View(model) : NotFound();

    /// <summary>format: a4, a5 or thermal.</summary>
    [Can(Perm.Sale)]
    public async Task<IActionResult> Print(int id, string format = "a4") =>
        await Bill(id, format is "a5" or "thermal" ? format : "a4") is { } model ? View(model) : NotFound();

    private async Task<BillModel?> Bill(int id, string format)
    {
        var shopId = ShopId;
        var bill = await db.SalesInvoices.AsNoTracking().Include(i => i.Lines).Include(i => i.Payments).FirstOrDefaultAsync(i => i.Id == id && i.ShopId == shopId);
        if (bill is null) return null;
        var productIds = bill.Lines.Select(l => l.ProductId).ToList();
        var batchIds = bill.Lines.Select(l => l.BatchId).ToList();
        var shop = user.ActiveShop;
        return new BillModel(bill, shop, await db.Companies.AsNoTracking().FirstAsync(c => c.Id == shop.CompanyId),
            bill.FarmerId is int f ? await db.Farmers.AsNoTracking().FirstOrDefaultAsync(x => x.Id == f) : null,
            await db.Products.AsNoTracking().Where(x => productIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id),
            await db.Batches.AsNoTracking().Where(x => batchIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id),
            await db.PosReferences.AsNoTracking().FirstOrDefaultAsync(r => r.SalesInvoiceId == id),
            await db.Licences.AsNoTracking().Where(l => l.ShopId == shopId).ToListAsync(),
            await db.SalesReturns.AsNoTracking().Include(r => r.Lines).Where(r => r.SalesInvoiceId == id).ToListAsync(), format);
    }

    [HttpPost, Can(Perm.SaleCancelRequest)]
    public async Task<IActionResult> RequestCancel(int id, string reason)
    {
        await sales.RequestCancellationAsync(ShopId, id, reason);
        TempData["Message"] = "Cancellation sent for approval.";
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost, Can(Perm.SaleReturn)]
    public async Task<IActionResult> Return(SalesReturnRequest request)
    {
        Guard.That(ModelState.IsValid, "Check the quantities on the form.");
        request.ShopId = ShopId;
        var result = await sales.ReturnAsync(request);
        TempData["Message"] = $"Credit note {result.DocumentNo} posted.";
        return RedirectToAction(nameof(Details), new { id = request.SalesInvoiceId });
    }

    [HttpPost, Can(Perm.PosReconcile)]
    public async Task<IActionResult> PosTreatment(int id, int billId, bool isReturn, string note)
    {
        await sales.RecordPosTreatmentAsync(ShopId, id, isReturn, note);
        TempData["Message"] = "PoS treatment recorded.";
        return RedirectToAction(nameof(Details), new { id = billId });
    }

    [HttpGet, Can(Perm.PosReconcile)]
    public IActionResult Reconcile() => View();

    [HttpPost, Can(Perm.PosReconcile)]
    public async Task<IActionResult> Reconcile(DateOnly from, DateOnly to, IFormFile? file)
    {
        Guard.That(file is { Length: > 0 and < 5_000_000 }, "Choose the exported .xlsx file.");
        await using var stream = file!.OpenReadStream();
        using var copy = new MemoryStream();
        await stream.CopyToAsync(copy);
        copy.Position = 0;
        var sheet = Xlsx.Read(copy).Values.FirstOrDefault(s => s.Count > 0);
        Guard.That(sheet is not null && sheet[0].ContainsKey("Reference") && sheet[0].ContainsKey("Quantity"), "The first sheet needs Reference and Quantity columns.");
        var rows = sheet!.Select(r => decimal.TryParse(r["Quantity"], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var qty)
            ? new PosExportRow(r["Reference"], Rounding.Qty(qty)) : throw new RuleException($"Quantity '{r["Quantity"]}' is not a number.")).ToList();
        var result = await operations.ReconcileAsync(ShopId, from, to, rows);
        ViewBag.Matches = result.Matches;
        ViewBag.OnlyOnPos = result.OnlyOnPos;
        return View();
    }
}
