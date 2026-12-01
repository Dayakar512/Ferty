using FertErp.Application;
using FertErp.Domain;
using FertErp.Infrastructure;
using FertErp.Infrastructure.Services;
using FertErp.Web.Infra;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FertErp.Web.Controllers;

public record ReceiptModel(List<Farmer> Farmers, Farmer? Farmer, decimal Balance, List<PostingContext.OpenItem> Open, List<Receipt> Recent,
    Dictionary<int, string> FarmerNames, string? Search);
public record PaymentModel(List<Supplier> Suppliers, Dictionary<int, decimal> Payable, List<SupplierPayment> Recent, List<Expense> Expenses);
public record DayCloseModel(DateOnly Date, DayFigures Figures, List<DayClose> History, List<Product> Subsidised, Dictionary<int, decimal> Book);

public class MoneyController(MoneyService money, PostingContext posting, FertDbContext db, WebCurrentUser user) : Controller
{
    private int ShopId => user.ActiveShop.Id;

    [Can(Perm.Receipt)]
    public async Task<IActionResult> Receipts(string? q, int? farmerId)
    {
        var shopId = ShopId;
        var term = q?.Trim();
        var matches = string.IsNullOrEmpty(term) ? new List<Farmer>()
            : await db.Farmers.AsNoTracking().Where(f => f.Mobile.StartsWith(term) || f.Name.Contains(term) || f.Village.StartsWith(term)).Take(30).ToListAsync();
        var farmer = farmerId is int id ? await db.Farmers.AsNoTracking().FirstOrDefaultAsync(f => f.Id == id) : null;
        var open = farmer is null ? new() : (await posting.OpenItemsAsync(farmer.Id)).Where(o => o.ShopId == shopId).ToList();
        var recent = await db.Receipts.AsNoTracking().Where(r => r.ShopId == shopId).OrderByDescending(r => r.Id).Take(30).ToListAsync();
        var ids = recent.Select(r => r.FarmerId).Distinct().ToList();
        return View(new ReceiptModel(matches, farmer, farmer is null ? 0 : await posting.FarmerBalanceAsync(farmer.Id), open, recent,
            await db.Farmers.AsNoTracking().Where(f => ids.Contains(f.Id)).ToDictionaryAsync(f => f.Id, f => f.Name), term));
    }

    [HttpPost, Can(Perm.Receipt)]
    public async Task<IActionResult> Receive(ReceiptRequest request)
    {
        request.ShopId = ShopId;
        Guard.That(ModelState.IsValid, "Check the amounts on the form.");
        var result = await money.ReceiveAsync(request);
        TempData["Message"] = $"Receipt {result.DocumentNo} posted.";
        return RedirectToAction(nameof(Receipts), new { farmerId = request.FarmerId });
    }

    [Can(Perm.Payments)]
    public async Task<IActionResult> Payments()
    {
        var shopId = ShopId;
        var account = await db.Accounts.Where(a => a.Code == AccountCodes.Payable).Select(a => a.Id).FirstAsync();
        var entryIds = db.JournalEntries.Where(e => e.ShopId == shopId).Select(e => e.Id);
        var lines = await db.JournalLines.AsNoTracking().Where(l => l.AccountId == account && entryIds.Contains(l.JournalEntryId)).ToListAsync();
        return View(new PaymentModel(await db.Suppliers.AsNoTracking().OrderBy(s => s.Name).ToListAsync(),
            lines.Where(l => l.SupplierId != null).GroupBy(l => l.SupplierId!.Value).ToDictionary(g => g.Key, g => g.Sum(l => l.Credit - l.Debit)),
            await db.SupplierPayments.AsNoTracking().Where(x => x.ShopId == shopId).OrderByDescending(x => x.Id).Take(30).ToListAsync(),
            await db.Expenses.AsNoTracking().Where(x => x.ShopId == shopId).OrderByDescending(x => x.Id).Take(30).ToListAsync()));
    }

    [HttpPost, Can(Perm.Payments)]
    public async Task<IActionResult> PaySupplier(string requestKey, int supplierId, PaymentMode mode, decimal amount, string? reference)
    {
        var result = await money.PaySupplierAsync(ShopId, requestKey, supplierId, mode, amount, reference);
        TempData["Message"] = $"Payment {result.DocumentNo} posted.";
        return RedirectToAction(nameof(Payments));
    }

    [HttpPost, Can(Perm.Payments)]
    public async Task<IActionResult> Expense(string requestKey, string head, PaymentMode mode, decimal amount, string narration)
    {
        var result = await money.ExpenseAsync(ShopId, requestKey, head, mode, amount, narration);
        TempData["Message"] = $"Expense {result.DocumentNo} posted.";
        return RedirectToAction(nameof(Payments));
    }

    [Can(Perm.DayCloseSubmit)]
    public async Task<IActionResult> DayClose(DateOnly? date)
    {
        var shopId = ShopId;
        var day = date ?? posting.Today;
        var subsidised = await db.Products.AsNoTracking().Where(x => x.IsSubsidised && x.IsActive).OrderBy(x => x.Name).ToListAsync();
        var balances = await db.StockBalances.AsNoTracking().Where(s => s.ShopId == shopId).ToListAsync();
        return View(new DayCloseModel(day, await money.DayFiguresAsync(shopId, day),
            await db.DayCloses.AsNoTracking().Where(d => d.ShopId == shopId).OrderByDescending(d => d.BusinessDate).Take(30).ToListAsync(),
            subsidised, balances.GroupBy(b => b.ProductId).ToDictionary(g => g.Key, g => g.Sum(b => b.Quantity))));
    }

    public class StockRow { public int ProductId { get; set; } public decimal? Physical { get; set; } public decimal? Pos { get; set; } public string? Explanation { get; set; } }

    [HttpPost, Can(Perm.DayCloseSubmit)]
    public async Task<IActionResult> SubmitDayClose(string requestKey, DateOnly date, Dictionary<string, int?> cash, decimal actualUpi, decimal actualCard,
        string? differenceReason, List<StockRow> stock)
    {
        Guard.That(ModelState.IsValid, "Check the counts on the form.");
        var denominations = cash.ToDictionary(c => int.Parse(c.Key.TrimStart('d')), c => c.Value ?? 0);
        var checks = stock.Where(s => s.Physical is not null).Select(s => new StockCheckInput(s.ProductId, s.Physical!.Value, s.Pos, s.Explanation)).ToList();
        await money.SubmitDayCloseAsync(ShopId, requestKey, date, denominations, actualUpi, actualCard, differenceReason, checks);
        TempData["Message"] = "Day close sent for manager approval.";
        return RedirectToAction(nameof(DayClose), new { date = date.ToString("yyyy-MM-dd") });
    }

    [HttpPost, Can(Perm.DayCloseApprove)]
    public async Task<IActionResult> DecideDayClose(int id, bool approve)
    {
        await money.DecideDayCloseAsync(ShopId, id, approve);
        TempData["Message"] = approve ? "The day is locked." : "Day close rejected.";
        return RedirectToAction("Index", "Approvals");
    }
}
