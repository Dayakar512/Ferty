using FertErp.Application;
using FertErp.Domain;
using Microsoft.EntityFrameworkCore;

namespace FertErp.Infrastructure.Services;

public record ReportInfo(string Key, string Group, string Title, string Permission);

/// <summary>Every report from section 6, as a plain table that the web layer prints or exports.</summary>
public partial class ReportService(PostingContext p)
{
    private FertDbContext Db => p.Db;

    public static readonly ReportInfo[] All =
    {
        new("daily-stock-price", "Statutory", "Daily stock and price display", Perm.Reports),
        new("fertilizer-register", "Statutory", "Fertilizer stock register", Perm.Reports),
        new("pesticide-register", "Statutory", "Pesticide stock register", Perm.Reports),
        new("pesticide-sales", "Statutory", "Pesticide sale register", Perm.Reports),
        new("seed-return", "Statutory", "Seed stock return (Form D working data)", Perm.Reports),
        new("licences", "Statutory", "Licence and source certificate list", Perm.Reports),
        new("pos-vs-erp", "Reconciliation", "PoS vs ERP sales", Perm.Reports),
        new("stock-recon", "Reconciliation", "PoS vs book vs physical stock", Perm.Reports),
        new("pos-pending", "Reconciliation", "Pending references and booking exceptions", Perm.Reports),
        new("daily-sales", "Sales", "Daily sales", Perm.Reports),
        new("sales-product", "Sales", "Sales by product", Perm.Reports),
        new("sales-company", "Sales", "Sales by company", Perm.Reports),
        new("sales-village", "Sales", "Sales by village", Perm.Reports),
        new("sales-farmer", "Sales", "Sales by farmer", Perm.Reports),
        new("sales-operator", "Sales", "Sales by operator", Perm.Reports),
        new("returns", "Sales", "Returns and cancellations", Perm.Reports),
        new("current-stock", "Stock", "Current stock", Perm.StockView),
        new("batch-ledger", "Stock", "Batch ledger", Perm.StockView),
        new("expiry", "Stock", "Expiry", Perm.StockView),
        new("low-slow", "Stock", "Low and slow-moving stock", Perm.StockView),
        new("damage", "Stock", "Damage and adjustments", Perm.StockView),
        new("valuation", "Stock", "Stock valuation", Perm.ReportsCost),
        new("purchase-register", "Purchases", "Purchase register", Perm.ReportsCost),
        new("supplier-ledger", "Purchases", "Supplier ledger", Perm.ReportsCost),
        new("rate-history", "Purchases", "Rate history", Perm.ReportsCost),
        new("scheme-claims", "Purchases", "Scheme claims", Perm.ReportsCost),
        new("farmer-ledger", "Credit", "Farmer ledger", Perm.Reports),
        new("season-dues", "Credit", "Season-wise dues", Perm.Reports),
        new("ageing", "Credit", "Ageing of dues", Perm.Reports),
        new("village-dues", "Credit", "Village-wise outstanding", Perm.Reports),
        new("collections", "Credit", "Collection performance", Perm.Reports),
        new("cash-book", "Finance", "Cash book", Perm.Reports),
        new("bank-book", "Finance", "Bank, UPI and card book", Perm.Reports),
        new("expenses", "Finance", "Expenses", Perm.Reports),
        new("gross-margin", "Finance", "Gross margin", Perm.ReportsProfit),
        new("profit-loss", "Finance", "Profit and loss", Perm.ReportsProfit),
        new("trial-balance", "Finance", "Trial balance", Perm.ReportsProfit),
        new("gst-sales", "GST", "Sales tax register", Perm.Reports),
        new("gst-purchases", "GST", "Input tax register", Perm.ReportsCost),
        new("gst-hsn", "GST", "HSN summary of sales", Perm.Reports),
        new("gstr3b", "GST", "GSTR-3B working summary", Perm.ReportsCost),
        new("price-changes", "Audit", "Price changes", Perm.ReportsAudit),
        new("overrides", "Audit", "Overrides and backdated entries", Perm.ReportsAudit),
        new("user-activity", "Audit", "User activity", Perm.ReportsAudit)
    };

    private static ReportTable Table(string title, string columns, IEnumerable<object?[]> rows, string? note = null) =>
        new(title, columns.Split('|').ToList(), rows.ToList(), note);

    public async Task<ReportTable> RunAsync(string key, ReportFilter f)
    {
        var info = All.FirstOrDefault(r => r.Key == key);
        Guard.That(info is not null, "Unknown report.");
        p.User.Require(info!.Permission); p.User.RequireShop(f.ShopId);
        Guard.That(f.From <= f.To, "The from date must not be after the to date.");
        var title = info.Title;
        return key switch
        {
            "daily-stock-price" => await DailyStockPrice(title, f),
            "fertilizer-register" => await StockRegister(title, f, CategoryType.Fertilizer, "Confirm columns against the current FCO Form N before use."),
            "pesticide-register" => await StockRegister(title, f, CategoryType.Pesticide, "Confirm columns against the current Insecticides Rules."),
            "seed-return" => await StockRegister(title, f, CategoryType.Seed, "Working data for Form D. Confirm the official layout."),
            "pesticide-sales" => await SaleLinesReport(title, f, CategoryType.Pesticide),
            "licences" => await LicenceList(title, f),
            "pos-vs-erp" => await PosVsErp(title, f),
            "stock-recon" => await StockRecon(title, f),
            "pos-pending" => await PosPending(title, f),
            "daily-sales" or "sales-product" or "sales-company" or "sales-village" or "sales-farmer" or "sales-operator" => await SalesGrouped(title, key, f),
            "returns" => await Returns(title, f),
            "current-stock" => await CurrentStock(title, f, false),
            "valuation" => await CurrentStock(title, f, true),
            "batch-ledger" => await BatchLedger(title, f),
            "expiry" => await Expiry(title, f),
            "low-slow" => await LowSlow(title, f),
            "damage" => await Damage(title, f),
            "purchase-register" => await PurchaseRegister(title, f),
            "supplier-ledger" => await PartyLedger(title, f, supplier: true),
            "farmer-ledger" => await PartyLedger(title, f, supplier: false),
            "rate-history" => await RateHistory(title, f, false),
            "price-changes" => await RateHistory(title, f, true),
            "scheme-claims" => await SchemeClaims(title, f),
            "season-dues" or "ageing" or "village-dues" => await Dues(title, key, f),
            "collections" => await Collections(title, f),
            "cash-book" => await Book(title, f, AccountCodes.Cash),
            "bank-book" => await Book(title, f, AccountCodes.Bank, AccountCodes.Upi, AccountCodes.Card),
            "expenses" => await ExpenseList(title, f),
            "gross-margin" => await GrossMargin(title, f),
            "profit-loss" => await ProfitLoss(title, f),
            "trial-balance" => await TrialBalance(title, f),
            "gst-sales" => await GstSales(title, f),
            "gst-purchases" => await GstPurchases(title, f),
            "gst-hsn" => await GstHsn(title, f),
            "gstr3b" => await Gstr3B(title, f),
            "overrides" => await Overrides(title, f),
            "user-activity" => await UserActivity(title, f),
            _ => throw new RuleException("Unknown report.")
        };
    }

    // ----- Lookups -----
    private async Task<Dictionary<int, Product>> Products() => await Db.Products.AsNoTracking().ToDictionaryAsync(x => x.Id);
    private async Task<Dictionary<int, Batch>> Batches(IEnumerable<int> ids)
    {
        var list = ids.Distinct().ToList();
        return await Db.Batches.AsNoTracking().Where(b => list.Contains(b.Id)).ToDictionaryAsync(b => b.Id);
    }
    private async Task<Dictionary<int, string>> UserNames() => await Db.Users.AsNoTracking().ToDictionaryAsync(u => u.Id, u => u.FullName);
    private async Task<Dictionary<int, Farmer>> Farmers() => await Db.Farmers.AsNoTracking().ToDictionaryAsync(x => x.Id);
    private async Task<Dictionary<int, string>> SupplierNames() => await Db.Suppliers.AsNoTracking().ToDictionaryAsync(x => x.Id, x => x.Name);
    private async Task<List<SalesInvoice>> Bills(ReportFilter f) => await Db.SalesInvoices.AsNoTracking().Include(i => i.Lines).Include(i => i.Payments)
        .Where(i => i.ShopId == f.ShopId && i.InvoiceDate >= f.From && i.InvoiceDate <= f.To).OrderBy(i => i.InvoiceDate).ThenBy(i => i.Id).ToListAsync();

    // ----- Statutory -----
    private async Task<ReportTable> DailyStockPrice(string title, ReportFilter f)
    {
        var date = f.To;
        var products = (await Products()).Values.Where(x => x.IsActive).OrderBy(x => x.Category).ThenBy(x => x.Name).ToList();
        var ledger = await Db.StockLedger.AsNoTracking().Where(l => l.ShopId == f.ShopId && l.DocDate < date)
            .GroupBy(l => l.ProductId).Select(g => new { g.Key, Qty = g.Sum(x => x.QuantityIn - x.QuantityOut) }).ToListAsync();
        var prices = await Db.PriceHistory.AsNoTracking().Where(x => x.EffectiveFrom <= date).ToListAsync();
        return Table($"{title} - {date:dd-MM-yyyy}", "Product|తెలుగు|Category|Unit|Opening stock|MRP|Notified max|Selling price", products.Select(x =>
        {
            var price = EffectiveDated.On(prices.Where(r => r.ProductId == x.Id), date, r => r.EffectiveFrom);
            return new object?[] { x.Name, x.NameTelugu, x.Category.ToString(), x.BaseUnit, ledger.FirstOrDefault(l => l.Key == x.Id)?.Qty ?? 0m,
                price?.Mrp, price?.NotifiedMaxPrice, price?.SellingRate };
        }));
    }

    private async Task<ReportTable> StockRegister(string title, ReportFilter f, CategoryType category, string note)
    {
        var products = (await Products()).Values.Where(x => x.Category == category && (f.ProductId == null || x.Id == f.ProductId)).ToList();
        var ids = products.Select(x => x.Id).ToList();
        var before = await Db.StockLedger.AsNoTracking().Where(l => l.ShopId == f.ShopId && l.DocDate < f.From && ids.Contains(l.ProductId))
            .GroupBy(l => l.ProductId).Select(g => new { g.Key, Qty = g.Sum(x => x.QuantityIn - x.QuantityOut) }).ToListAsync();
        var during = await Db.StockLedger.AsNoTracking()
            .Where(l => l.ShopId == f.ShopId && l.DocDate >= f.From && l.DocDate <= f.To && ids.Contains(l.ProductId)).ToListAsync();
        var rows = new List<object?[]>();
        foreach (var x in products.OrderBy(x => x.Name))
        {
            var opening = before.FirstOrDefault(b => b.Key == x.Id)?.Qty ?? 0m;
            var moves = during.Where(l => l.ProductId == x.Id).ToList();
            decimal Net(params MovementType[] types) => moves.Where(m => types.Contains(m.Type)).Sum(m => m.QuantityIn - m.QuantityOut);
            var received = Net(MovementType.Purchase, MovementType.Opening);
            var sold = -Net(MovementType.Sale, MovementType.SaleCancel, MovementType.SaleReturn);
            var supplierReturn = -Net(MovementType.PurchaseReturn);
            var other = Net(MovementType.Adjustment, MovementType.Repack);
            if (opening == 0 && moves.Count == 0) continue;
            rows.Add(new object?[] { x.Name, x.BaseUnit, opening, received, sold, supplierReturn, other, opening + received - sold - supplierReturn + other });
        }
        return Table(title, "Product|Unit|Opening|Received|Net sold|Returned to supplier|Other adjustments|Closing", rows, note);
    }

    private async Task<ReportTable> SaleLinesReport(string title, ReportFilter f, CategoryType category)
    {
        var products = await Products();
        var bills = (await Bills(f)).Where(i => i.Status == DocStatus.Posted).ToList();
        var lines = bills.SelectMany(i => i.Lines.Select(l => (Bill: i, Line: l))).Where(x => products[x.Line.ProductId].Category == category).ToList();
        var batches = await Batches(lines.Select(l => l.Line.BatchId));
        var farmers = await Farmers();
        return Table(title, "Date|Memo no|Buyer|Village|Product|Batch|Expiry|Quantity|Unit|Amount", lines.Select(x => new object?[]
        {
            x.Bill.InvoiceDate, x.Bill.DocNumber, x.Bill.BuyerName, x.Bill.FarmerId is int id ? farmers[id].Village : "",
            products[x.Line.ProductId].Name, batches[x.Line.BatchId].BatchNo, batches[x.Line.BatchId].ExpiryDate,
            x.Line.Quantity, x.Line.UnitName, x.Line.LineTotal
        }));
    }

    private async Task<ReportTable> LicenceList(string title, ReportFilter f)
    {
        var licences = await Db.Licences.AsNoTracking().Where(l => l.ShopId == f.ShopId).ToListAsync();
        var certificates = await Db.SourceCertificates.AsNoTracking().Where(l => l.ShopId == f.ShopId).ToListAsync();
        var suppliers = await SupplierNames();
        return Table(title, "Document|Type|Number|Issued by / supplier|Valid to|Status", licences.Select(l =>
                new object?[] { "Licence", l.Type.ToString(), l.Number, l.Authority, l.ValidTo, l.Status.ToString() })
            .Concat(certificates.Select(c => new object?[] { "Source certificate", c.Type.ToString(), c.Number,
                suppliers.GetValueOrDefault(c.SupplierId), c.ValidTo, c.ValidTo < p.Today ? "Expired" : "Valid" })));
    }

    // ----- Reconciliation -----
    private async Task<ReportTable> PosVsErp(string title, ReportFilter f)
    {
        var refs = await Db.PosReferences.AsNoTracking().Where(r => r.ShopId == f.ShopId && r.TransactionDate >= f.From && r.TransactionDate <= f.To).ToListAsync();
        var ids = refs.Select(r => r.SalesInvoiceId).ToList();
        var bills = await Db.SalesInvoices.AsNoTracking().Include(i => i.Lines).Where(i => ids.Contains(i.Id)).ToDictionaryAsync(i => i.Id);
        return Table(title, "PoS date|PoS reference|Bill|Buyer|Subsidised quantity|Amount|Bill status|PoS status|Note", refs.OrderBy(r => r.TransactionDate).Select(r =>
        {
            var b = bills[r.SalesInvoiceId];
            var lines = b.Lines.Where(l => l.IsSubsidised).ToList();
            return new object?[] { r.TransactionDate, r.Reference, b.DocNumber, b.BuyerName, lines.Sum(l => l.BaseQuantity),
                lines.Sum(l => l.LineTotal), b.Status.ToString(), b.PosStatus.ToString(), r.ReconciliationNote };
        }));
    }

    private async Task<ReportTable> StockRecon(string title, ReportFilter f)
    {
        var products = await Products();
        var rows = await Db.StockReconciliations.AsNoTracking().Where(r => r.ShopId == f.ShopId && r.BusinessDate >= f.From && r.BusinessDate <= f.To)
            .OrderBy(r => r.BusinessDate).ToListAsync();
        return Table(title, "Date|Product|Book|Physical|PoS|Physical minus book|PoS minus book|Explanation", rows.Select(r => new object?[]
        {
            r.BusinessDate, products[r.ProductId].Name, r.BookQuantity, r.PhysicalQuantity, r.PosQuantity,
            r.PhysicalQuantity - r.BookQuantity, r.PosQuantity - r.BookQuantity, r.Explanation
        }));
    }

    private async Task<ReportTable> PosPending(string title, ReportFilter f)
    {
        var bills = await Bills(f);
        var rows = new List<object?[]>();
        rows.AddRange(bills.Where(b => b.Status == DocStatus.Posted && b.PosStatus is PosStatus.Pending or PosStatus.Mismatch)
            .Select(b => new object?[] { "PoS " + b.PosStatus, b.DocNumber, b.InvoiceDate, b.BuyerName, b.TotalAmount }));
        var cancelled = await Db.SalesInvoices.AsNoTracking().Where(b => b.ShopId == f.ShopId && b.CancelPosTreatment == PosTreatment.Pending).ToListAsync();
        rows.AddRange(cancelled.Select(b => new object?[] { "Cancellation: PoS treatment pending", b.DocNumber, b.CancelledOn, b.BuyerName, b.TotalAmount }));
        var returns = await Db.SalesReturns.AsNoTracking().Where(r => r.ShopId == f.ShopId && r.PosTreatment == PosTreatment.Pending).ToListAsync();
        rows.AddRange(returns.Select(r => new object?[] { "Return: PoS treatment pending", r.DocNumber, r.ReturnDate, "", r.TotalAmount }));
        var now = p.Now;
        var bookings = await Db.FertilizerBookings.AsNoTracking().Where(b => b.ShopId == f.ShopId && b.SalesInvoiceId == null && b.ExpiresAtUtc < now).ToListAsync();
        var farmers = await Farmers();
        rows.AddRange(bookings.Where(b => IndiaTime.Today(b.BookedAtUtc) >= f.From && IndiaTime.Today(b.BookedAtUtc) <= f.To)
            .Select(b => new object?[] { "Booking expired unused", b.BookingRef, IndiaTime.Today(b.BookedAtUtc), farmers[b.FarmerId].Name, null }));
        return Table(title, "Exception|Reference|Date|Buyer|Amount", rows);
    }

    // ----- Sales -----
    private async Task<ReportTable> SalesGrouped(string title, string key, ReportFilter f)
    {
        var bills = (await Bills(f)).Where(b => b.Status == DocStatus.Posted && (f.FarmerId == null || b.FarmerId == f.FarmerId)).ToList();
        var note = "Gross bills excluding cancellations. Credit notes are listed in Returns and cancellations.";
        if (key == "daily-sales")
            return Table(title, "Date|Bills|Taxable|GST|Total|Credit", bills.GroupBy(b => b.InvoiceDate).Select(g => new object?[]
                { g.Key, g.Count(), g.Sum(x => x.TaxableAmount), g.Sum(x => x.Cgst + x.Sgst), g.Sum(x => x.TotalAmount), g.Sum(x => x.CreditAmount) }), note);
        var products = await Products();
        var farmers = await Farmers();
        var users = await UserNames();
        var makers = await Db.Manufacturers.AsNoTracking().ToDictionaryAsync(m => m.Id, m => m.Name);
        Func<SalesInvoice, SalesInvoiceLine, string> by = key switch
        {
            "sales-product" => (_, l) => products[l.ProductId].Name,
            "sales-company" => (_, l) => makers.GetValueOrDefault(products[l.ProductId].ManufacturerId, ""),
            "sales-village" => (b, _) => b.FarmerId is int id ? farmers[id].Village : "Walk-in",
            "sales-farmer" => (b, _) => b.FarmerId is int id ? $"{farmers[id].Name} ({farmers[id].Village})" : "Walk-in",
            _ => (b, _) => users.GetValueOrDefault(b.CreatedByUserId, "")
        };
        var lines = bills.SelectMany(b => b.Lines.Select(l => (Key: by(b, l), Bill: b.Id, Line: l)));
        return Table(title, "Group|Bills|Quantity|Taxable|Total", lines.GroupBy(x => x.Key).OrderByDescending(g => g.Sum(x => x.Line.LineTotal)).Select(g =>
            new object?[] { g.Key, g.Select(x => x.Bill).Distinct().Count(), g.Sum(x => x.Line.BaseQuantity), g.Sum(x => x.Line.TaxableAmount), g.Sum(x => x.Line.LineTotal) }),
            key is "sales-product" ? note : note + " Quantity adds base units of different products.");
    }

    private async Task<ReportTable> Returns(string title, ReportFilter f)
    {
        var returns = await Db.SalesReturns.AsNoTracking().Where(r => r.ShopId == f.ShopId && r.ReturnDate >= f.From && r.ReturnDate <= f.To).ToListAsync();
        var cancelled = await Db.SalesInvoices.AsNoTracking().Where(b => b.ShopId == f.ShopId && b.CancelledOn >= f.From && b.CancelledOn <= f.To).ToListAsync();
        return Table(title, "Date|Kind|Number|Reason|Amount|PoS treatment",
            returns.Select(r => new object?[] { r.ReturnDate, "Return", r.DocNumber, r.Reason, r.TotalAmount, r.PosTreatment.ToString() })
            .Concat(cancelled.Select(b => new object?[] { b.CancelledOn, "Cancellation", b.DocNumber, b.CancelReason, b.TotalAmount, b.CancelPosTreatment.ToString() }))
            .OrderBy(r => (DateOnly?)r[0]));
    }

    // ----- Stock -----
    private async Task<ReportTable> CurrentStock(string title, ReportFilter f, bool withValue)
    {
        var balances = await Db.StockBalances.AsNoTracking().Where(s => s.ShopId == f.ShopId && s.Quantity != 0 && (f.ProductId == null || s.ProductId == f.ProductId)).ToListAsync();
        var products = await Products();
        var batches = await Batches(balances.Select(b => b.BatchId));
        var godowns = await Db.Godowns.AsNoTracking().ToDictionaryAsync(g => g.Id, g => g.Name);
        var rows = new List<object?[]>();
        foreach (var s in balances.OrderBy(s => products[s.ProductId].Name).ThenBy(s => batches[s.BatchId].ExpiryDate))
        {
            var row = new List<object?> { products[s.ProductId].Name, batches[s.BatchId].BatchNo, batches[s.BatchId].ExpiryDate, godowns[s.GodownId], s.Quantity, products[s.ProductId].BaseUnit };
            if (withValue)
            {
                var cost = await p.UnitCostAsync(f.ShopId, s.BatchId);
                row.Add(cost); row.Add(Rounding.Money(cost * s.Quantity));
            }
            rows.Add(row.ToArray());
        }
        return Table(title, "Product|Batch|Expiry|Godown|Quantity|Unit" + (withValue ? "|Unit cost|Value" : ""), rows,
            "Position as of now." + (withValue ? " Valued at weighted average landed cost per batch." : ""));
    }

    private async Task<ReportTable> BatchLedger(string title, ReportFilter f)
    {
        var search = f.Search?.Trim().ToUpperInvariant();
        List<int>? batchIds = string.IsNullOrEmpty(search) ? null : await Db.Batches.Where(b => b.BatchNo == search).Select(b => b.Id).ToListAsync();
        var query = Db.StockLedger.AsNoTracking().Where(l => l.ShopId == f.ShopId && l.DocDate >= f.From && l.DocDate <= f.To && (f.ProductId == null || l.ProductId == f.ProductId));
        if (batchIds is not null) query = query.Where(l => batchIds.Contains(l.BatchId));
        var rows = await query.OrderBy(l => l.Id).Take(5000).ToListAsync();
        var products = await Products();
        var batches = await Batches(rows.Select(r => r.BatchId));
        return Table(title, "Date|Product|Batch|Movement|Document|In|Out", rows.Select(l => new object?[]
            { l.DocDate, products[l.ProductId].Name, batches[l.BatchId].BatchNo, l.Type.ToString(), l.DocumentNo, l.QuantityIn, l.QuantityOut }),
            rows.Count == 5000 ? "Only the first 5000 rows are shown. Narrow the filter." : "Filter by batch number in the search box.");
    }

    private async Task<ReportTable> Expiry(string title, ReportFilter f)
    {
        var balances = await Db.StockBalances.AsNoTracking().Where(s => s.ShopId == f.ShopId && s.Quantity > 0).ToListAsync();
        var batches = await Batches(balances.Select(b => b.BatchId));
        var products = await Products();
        return Table(title, "Expiry|Days left|Product|Batch|Quantity|Status", balances.Where(s => batches[s.BatchId].ExpiryDate is { } e && e <= f.To)
            .OrderBy(s => batches[s.BatchId].ExpiryDate).Select(s =>
            {
                var expiry = batches[s.BatchId].ExpiryDate!.Value;
                var days = expiry.DayNumber - p.Today.DayNumber;
                return new object?[] { expiry, days, products[s.ProductId].Name, batches[s.BatchId].BatchNo, s.Quantity, days < 0 ? "Expired" : "Near expiry" };
            }), "Shows stock expiring on or before the to date.");
    }

    private async Task<ReportTable> LowSlow(string title, ReportFilter f)
    {
        var products = (await Products()).Values.Where(x => x.IsActive).ToList();
        var balances = await Db.StockBalances.AsNoTracking().Where(s => s.ShopId == f.ShopId).ToListAsync();
        var sales = await Db.StockLedger.AsNoTracking().Where(l => l.ShopId == f.ShopId && l.Type == MovementType.Sale && l.DocDate >= f.From && l.DocDate <= f.To)
            .GroupBy(l => l.ProductId).Select(g => new { g.Key, Qty = g.Sum(x => x.QuantityOut) }).ToListAsync();
        var rows = new List<object?[]>();
        foreach (var x in products.OrderBy(x => x.Name))
        {
            var stock = balances.Where(b => b.ProductId == x.Id).Sum(b => b.Quantity);
            var sold = sales.FirstOrDefault(s => s.Key == x.Id)?.Qty ?? 0;
            var flag = x.ReorderLevel > 0 && stock <= x.ReorderLevel ? "Low" : stock > 0 && sold == 0 ? "No sales in period" : stock > 0 && sold < stock / 4 ? "Slow" : null;
            if (flag is not null) rows.Add(new object?[] { x.Name, stock, x.ReorderLevel, sold, flag });
        }
        return Table(title, "Product|Stock|Reorder level|Sold in period|Flag", rows);
    }

    private async Task<ReportTable> Damage(string title, ReportFilter f)
    {
        var start = IndiaTime.ToUtc(f.From.ToDateTime(TimeOnly.MinValue));
        var end = IndiaTime.ToUtc(f.To.AddDays(1).ToDateTime(TimeOnly.MinValue));
        var rows = await Db.StockAdjustments.AsNoTracking().Where(a => a.ShopId == f.ShopId && a.CreatedAtUtc >= start && a.CreatedAtUtc < end).ToListAsync();
        var batches = await Batches(rows.Select(r => r.BatchId));
        var products = await Products();
        var users = await UserNames();
        return Table(title, "Date|Product|Batch|Reason|Change|Notes|Status|Created by|Decided by", rows.Select(a => new object?[]
        {
            IndiaTime.Today(a.CreatedAtUtc), products[batches[a.BatchId].ProductId].Name, batches[a.BatchId].BatchNo, a.Reason.ToString(), a.QuantityChange,
            a.Notes, a.Status.ToString(), users.GetValueOrDefault(a.CreatedByUserId), a.DecidedByUserId is int d ? users.GetValueOrDefault(d) : ""
        }), "Stock transfers (FR-15) are not part of this version.");
    }
}
