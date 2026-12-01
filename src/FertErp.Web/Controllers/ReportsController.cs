using FertErp.Application;
using FertErp.Domain;
using FertErp.Infrastructure;
using FertErp.Infrastructure.Services;
using FertErp.Web.Infra;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FertErp.Web.Controllers;

public record ReportPageModel(ReportInfo Info, ReportFilter Filter, ReportTable? Table, string? Error, List<Option> Products, List<Option> Farmers, List<Option> Suppliers);
public record InspectionModel(Shop Shop, ReportFilter Filter, List<ReportTable> Tables);

public class ReportsController(ReportService reports, FertDbContext db, WebCurrentUser user, IClock clock) : Controller
{
    private static readonly string[] InspectionKeys = { "licences", "daily-stock-price", "fertilizer-register", "pesticide-register", "pesticide-sales", "seed-return" };
    private const string XlsxType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    // The shop always comes from the signed-in user, never from the query string.
    private ReportFilter Filter(DateOnly? from, DateOnly? to, int? productId = null, int? farmerId = null, int? supplierId = null, string? q = null)
    {
        var today = IndiaTime.Today(clock.UtcNow);
        return new ReportFilter(user.ActiveShop.Id, from ?? new DateOnly(today.Year, today.Month, 1), to ?? today, productId, farmerId, supplierId, q);
    }

    [Can(Perm.StockView)]
    public IActionResult Index() => View(ReportService.All.Where(r => user.Has(r.Permission)).ToList());

    [Can(Perm.StockView)]
    public async Task<IActionResult> Run(string id, DateOnly? from, DateOnly? to, int? productId, int? farmerId, int? supplierId, string? q)
    {
        var info = ReportService.All.FirstOrDefault(r => r.Key == id);
        if (info is null) return NotFound();
        user.Require(info.Permission);
        var filter = Filter(from, to, productId, farmerId, supplierId, q);
        ReportTable? table = null;
        string? error = null;
        try { table = await reports.RunAsync(id, filter); }
        catch (RuleException ex) { error = ex.Message; }
        var products = (await db.Products.AsNoTracking().OrderBy(x => x.Name).ToListAsync()).Select(x => new Option(x.Id.ToString(), x.Name)).ToList();
        var farmers = id == "farmer-ledger" || id.StartsWith("sales-") || id == "season-dues"
            ? (await db.Farmers.AsNoTracking().OrderBy(x => x.Name).ToListAsync()).Select(x => new Option(x.Id.ToString(), $"{x.Name}, {x.Village}")).ToList() : new();
        var suppliers = (await db.Suppliers.AsNoTracking().OrderBy(x => x.Name).ToListAsync()).Select(x => new Option(x.Id.ToString(), x.Name)).ToList();
        return View(new ReportPageModel(info, filter, table, error, products, farmers, suppliers));
    }

    private static (string, IReadOnlyList<string>, IReadOnlyList<object?[]>) Sheet(ReportTable t, string name) => (name, t.Columns, t.Rows);

    [Can(Perm.Export)]
    public async Task<IActionResult> Export(string id, DateOnly? from, DateOnly? to, int? productId, int? farmerId, int? supplierId, string? q)
    {
        var table = await reports.RunAsync(id, Filter(from, to, productId, farmerId, supplierId, q));
        return File(Xlsx.Write(new[] { Sheet(table, id) }), XlsxType, $"{id}-{IndiaTime.Today(clock.UtcNow):yyyyMMdd}.xlsx");
    }

    private async Task<List<ReportTable>> Inspection(ReportFilter filter)
    {
        var tables = new List<ReportTable>();
        foreach (var key in InspectionKeys) tables.Add(await reports.RunAsync(key, filter));
        return tables;
    }

    [Can(Perm.Reports)]
    public async Task<IActionResult> InspectionPack(DateOnly? from, DateOnly? to)
    {
        var filter = Filter(from, to);
        return View(new InspectionModel(user.ActiveShop, filter, await Inspection(filter)));
    }

    [Can(Perm.Export)]
    public async Task<IActionResult> InspectionExport(DateOnly? from, DateOnly? to)
    {
        var tables = await Inspection(Filter(from, to));
        return File(Xlsx.Write(tables.Select((t, i) => Sheet(t, InspectionKeys[i])).ToList()), XlsxType, "inspection-pack.xlsx");
    }
}
