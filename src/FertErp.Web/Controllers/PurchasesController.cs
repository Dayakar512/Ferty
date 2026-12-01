using FertErp.Application;
using FertErp.Domain;
using FertErp.Infrastructure;
using FertErp.Infrastructure.Services;
using FertErp.Web.Infra;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FertErp.Web.Controllers;

public record PurchaseListModel(List<PurchaseInvoice> Invoices, Dictionary<int, string> Suppliers);
public record PurchaseNewModel(List<Supplier> Suppliers, List<Godown> Godowns, List<Product> Products, DateOnly Today);
public record PurchaseDetailsModel(PurchaseInvoice Invoice, Supplier Supplier, Dictionary<int, Product> Products, Dictionary<int, Batch> Batches,
    List<Godown> Godowns, List<PurchaseReturn> Returns);
public record SchemeModel(List<SchemeClaim> Claims, Dictionary<int, string> Suppliers, List<Supplier> Active);

public class PurchasesController(PurchaseService purchases, FertDbContext db, WebCurrentUser user, IClock clock) : Controller
{
    private int ShopId => user.ActiveShop.Id;
    private Task<Dictionary<int, string>> SupplierNames() => db.Suppliers.AsNoTracking().ToDictionaryAsync(s => s.Id, s => s.Name);

    [Can(Perm.Purchase)]
    public async Task<IActionResult> Index()
    {
        var shopId = ShopId;
        return View(new PurchaseListModel(await db.PurchaseInvoices.AsNoTracking().Where(i => i.ShopId == shopId).OrderByDescending(i => i.Id).Take(300).ToListAsync(), await SupplierNames()));
    }

    [Can(Perm.Purchase)]
    public async Task<IActionResult> New()
    {
        var shopId = ShopId;
        return View(new PurchaseNewModel(await db.Suppliers.AsNoTracking().Where(s => s.IsActive).OrderBy(s => s.Name).ToListAsync(),
            await db.Godowns.AsNoTracking().Where(g => g.ShopId == shopId && g.IsActive && !g.IsQuarantine).ToListAsync(),
            await db.Products.AsNoTracking().Where(p => p.IsActive).OrderBy(p => p.Name).ToListAsync(), IndiaTime.Today(clock.UtcNow)));
    }

    [HttpPost, Can(Perm.Purchase)]
    public async Task<IActionResult> New(PurchaseRequest request)
    {
        request.ShopId = ShopId;
        // Blank rows on the form are ignored.
        request.Lines = request.Lines.Where(l => l.ProductId > 0).ToList();
        Guard.That(ModelState.IsValid, "Check the dates and numbers on the form.");
        var result = await purchases.PostAsync(request);
        TempData["Message"] = $"Purchase {result.DocumentNo} posted.";
        return RedirectToAction(nameof(Details), new { id = result.DocumentId });
    }

    [Can(Perm.Purchase)]
    public async Task<IActionResult> Details(int id)
    {
        var shopId = ShopId;
        var invoice = await db.PurchaseInvoices.AsNoTracking().Include(i => i.Lines).FirstOrDefaultAsync(i => i.Id == id && i.ShopId == shopId);
        if (invoice is null) return NotFound();
        var productIds = invoice.Lines.Select(l => l.ProductId).ToList();
        var batchIds = invoice.Lines.Select(l => l.BatchId).ToList();
        return View(new PurchaseDetailsModel(invoice, await db.Suppliers.AsNoTracking().FirstAsync(s => s.Id == invoice.SupplierId),
            await db.Products.AsNoTracking().Where(x => productIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id),
            await db.Batches.AsNoTracking().Where(x => batchIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id),
            await db.Godowns.AsNoTracking().Where(g => g.ShopId == shopId).ToListAsync(),
            await db.PurchaseReturns.AsNoTracking().Include(r => r.Lines).Where(r => r.PurchaseInvoiceId == id).ToListAsync()));
    }

    [HttpPost, Can(Perm.PurchaseReturn)]
    public async Task<IActionResult> Return(PurchaseReturnRequest request)
    {
        Guard.That(ModelState.IsValid, "Check the quantities on the form.");
        request.ShopId = ShopId;
        var result = await purchases.ReturnAsync(request);
        TempData["Message"] = $"Debit note {result.DocumentNo} posted.";
        return RedirectToAction(nameof(Details), new { id = request.PurchaseInvoiceId });
    }

    [Can(Perm.PurchaseReturn)]
    public async Task<IActionResult> Schemes()
    {
        var shopId = ShopId;
        return View(new SchemeModel(await db.SchemeClaims.AsNoTracking().Where(c => c.ShopId == shopId).OrderByDescending(c => c.Id).Take(200).ToListAsync(),
            await SupplierNames(), await db.Suppliers.AsNoTracking().Where(s => s.IsActive).ToListAsync()));
    }

    [HttpPost, Can(Perm.PurchaseReturn)]
    public async Task<IActionResult> Claim(string requestKey, int supplierId, string schemeName, decimal amount)
    {
        await purchases.ClaimSchemeAsync(ShopId, requestKey, supplierId, schemeName, amount);
        return RedirectToAction(nameof(Schemes));
    }

    [HttpPost, Can(Perm.Payments)]
    public async Task<IActionResult> Settle(string requestKey, int id, bool adjustPayable)
    {
        await purchases.SettleSchemeAsync(ShopId, requestKey, id, adjustPayable);
        TempData["Message"] = "Claim settled.";
        // An accountant can settle but may not have the claims page.
        return HttpContext.RequestServices.GetRequiredService<ICurrentUser>().Has(Perm.PurchaseReturn)
            ? RedirectToAction(nameof(Schemes)) : RedirectToAction("Index", "Home");
    }
}
