using FertErp.Application;
using FertErp.Domain;
using Microsoft.EntityFrameworkCore;

namespace FertErp.Infrastructure.Services;

public partial class ReportService
{
    // ----- Purchases -----
    private async Task<List<PurchaseInvoice>> PurchasesIn(ReportFilter f) => await Db.PurchaseInvoices.AsNoTracking()
        .Where(i => i.ShopId == f.ShopId && i.PostingDate >= f.From && i.PostingDate <= f.To && (f.SupplierId == null || i.SupplierId == f.SupplierId))
        .OrderBy(i => i.PostingDate).ToListAsync();

    private async Task<ReportTable> PurchaseRegister(string title, ReportFilter f)
    {
        var suppliers = await SupplierNames();
        return Table(title, "Posted|Number|Supplier|Supplier invoice|Invoice date|Taxable|CGST|SGST|IGST|Charges|Payable", (await PurchasesIn(f)).Select(i => new object?[]
            { i.PostingDate, i.DocNumber, suppliers[i.SupplierId], i.SupplierInvoiceNo, i.InvoiceDate, i.TaxableAmount, i.Cgst, i.Sgst, i.Igst, i.Freight + i.Loading + i.Unloading, i.TotalAmount }),
            "Purchase orders and pending quantities (FR-08) are not part of this version.");
    }

    private async Task<ReportTable> PartyLedger(string title, ReportFilter f, bool supplier)
    {
        var code = supplier ? AccountCodes.Payable : AccountCodes.Receivable;
        var account = await Db.Accounts.Where(a => a.Code == code).Select(a => a.Id).FirstAsync();
        var party = supplier ? f.SupplierId : f.FarmerId;
        Guard.That(party is not null, supplier ? "Select a supplier." : "Select a farmer.");
        var entries = await Db.JournalEntries.AsNoTracking().Include(e => e.Lines)
            .Where(e => e.ShopId == f.ShopId && e.EntryDate <= f.To && e.Lines.Any(l => l.AccountId == account && (supplier ? l.SupplierId == party : l.FarmerId == party)))
            .OrderBy(e => e.EntryDate).ThenBy(e => e.Id).ToListAsync();
        var name = supplier ? (await SupplierNames()).GetValueOrDefault(party!.Value) : (await Farmers()).GetValueOrDefault(party!.Value)?.Name;
        decimal balance = 0;
        var rows = new List<object?[]>();
        var openingShown = false;
        foreach (var e in entries)
        {
            var lines = e.Lines.Where(l => l.AccountId == account && (supplier ? l.SupplierId == party : l.FarmerId == party)).ToList();
            var debit = lines.Sum(l => l.Debit); var credit = lines.Sum(l => l.Credit);
            if (e.EntryDate >= f.From && !openingShown) { rows.Add(new object?[] { f.From, "", "Opening balance", null, null, balance }); openingShown = true; }
            balance += supplier ? credit - debit : debit - credit;
            if (e.EntryDate >= f.From) rows.Add(new object?[] { e.EntryDate, e.DocumentNo, e.Narration, debit, credit, balance });
        }
        if (!openingShown) rows.Add(new object?[] { f.From, "", "Opening balance", null, null, balance });
        return Table($"{title} - {name}", "Date|Document|Details|Debit|Credit|Balance", rows,
            supplier ? "A positive balance is payable to the supplier." : "A positive balance is due from the farmer; negative is an advance. This shop only.");
    }

    private async Task<ReportTable> RateHistory(string title, ReportFilter f, bool changesInRange)
    {
        var rows = await Db.PriceHistory.AsNoTracking().Where(r => (f.ProductId == null || r.ProductId == f.ProductId) && r.EffectiveFrom <= f.To).ToListAsync();
        if (changesInRange) rows = rows.Where(r => r.EffectiveFrom >= f.From).ToList();
        var products = await Products();
        return Table(title, "Product|Effective from|MRP|Notified max|Selling|Purchase", rows.OrderBy(r => products[r.ProductId].Name).ThenBy(r => r.EffectiveFrom)
            .Select(r => new object?[] { products[r.ProductId].Name, r.EffectiveFrom, r.Mrp, r.NotifiedMaxPrice, r.SellingRate, r.PurchaseRate }),
            changesInRange ? "Who changed a price is shown in User activity." : null);
    }

    private async Task<ReportTable> SchemeClaims(string title, ReportFilter f)
    {
        var rows = await Db.SchemeClaims.AsNoTracking().Where(c => c.ShopId == f.ShopId && c.ClaimDate >= f.From && c.ClaimDate <= f.To).ToListAsync();
        var suppliers = await SupplierNames();
        return Table(title, "Claim date|Supplier|Scheme|Amount|Status|Settled on", rows.Select(c => new object?[]
            { c.ClaimDate, suppliers[c.SupplierId], c.SchemeName, c.Amount, c.Status.ToString(), c.SettledDate }));
    }

    // ----- Credit -----
    private async Task<ReportTable> Dues(string title, string key, ReportFilter f)
    {
        var bills = await Db.SalesInvoices.AsNoTracking().Where(i => i.ShopId == f.ShopId && i.Status == DocStatus.Posted && i.CreditAmount > 0 && i.InvoiceDate <= f.To).ToListAsync();
        var opening = await Db.OpeningDues.AsNoTracking().Where(d => d.ShopId == f.ShopId).ToListAsync();
        var allocations = await Db.Allocations.AsNoTracking().Where(a => a.ShopId == f.ShopId).ToListAsync();
        var byBill = allocations.Where(a => a.SalesInvoiceId != null).ToLookup(a => a.SalesInvoiceId!.Value);
        var byOpening = allocations.Where(a => a.OpeningDueId != null).ToLookup(a => a.OpeningDueId!.Value);
        var farmers = await Farmers();
        var items = bills.Select(b => (b.FarmerId, Season: $"{b.Season} {b.SeasonYear}", Due: b.DueDate ?? b.InvoiceDate, Open: b.CreditAmount - byBill[b.Id].Sum(a => a.Amount), Ref: b.DocNumber))
            .Select(x => (FarmerId: x.FarmerId!.Value, x.Season, x.Due, x.Open, x.Ref))
            .Concat(opening.Select(d => (FarmerId: d.FarmerId, Season: $"{d.Season} {d.SeasonYear}", Due: d.DueDate, Open: d.Amount - byOpening[d.Id].Sum(a => a.Amount), Ref: "Opening due")))
            .Where(x => x.Open > 0 && (f.FarmerId == null || x.FarmerId == f.FarmerId)).ToList();
        const string note = "Open amounts as of now for bills dated up to the to date.";
        if (key == "season-dues")
            return Table(title, "Season|Farmer|Village|Bill|Due date|Open amount", items.OrderBy(i => i.Season).ThenBy(i => i.Due).Select(i => new object?[]
                { i.Season, farmers[i.FarmerId].Name, farmers[i.FarmerId].Village, i.Ref, i.Due, i.Open }), note);
        if (key == "village-dues")
            return Table(title, "Village|Farmers|Outstanding|Overdue", items.GroupBy(i => farmers[i.FarmerId].Village).OrderByDescending(g => g.Sum(x => x.Open)).Select(g => new object?[]
                { g.Key, g.Select(x => x.FarmerId).Distinct().Count(), g.Sum(x => x.Open), g.Where(x => x.Due < p.Today).Sum(x => x.Open) }), note);
        var today = p.Today.DayNumber;
        return Table(title, "Farmer|Village|Not due|1-30 days|31-90 days|Over 90 days|Total", items.GroupBy(i => i.FarmerId).Select(g =>
        {
            decimal Band(int min, int max) => g.Where(x => today - x.Due.DayNumber >= min && today - x.Due.DayNumber <= max).Sum(x => x.Open);
            return new object?[] { farmers[g.Key].Name, farmers[g.Key].Village, Band(int.MinValue, 0), Band(1, 30), Band(31, 90), Band(91, int.MaxValue), g.Sum(x => x.Open) };
        }), note);
    }

    private async Task<ReportTable> Collections(string title, ReportFilter f)
    {
        var receipts = await Db.Receipts.AsNoTracking().Where(r => r.ShopId == f.ShopId && r.ReceiptDate >= f.From && r.ReceiptDate <= f.To).OrderBy(r => r.ReceiptDate).ToListAsync();
        var farmers = await Farmers();
        var users = await UserNames();
        return Table(title, "Date|Receipt|Farmer|Village|Mode|Amount|Collected by", receipts.Select(r => new object?[]
            { r.ReceiptDate, r.DocNumber, farmers[r.FarmerId].Name, farmers[r.FarmerId].Village, r.Mode.ToString(), r.Amount, users.GetValueOrDefault(r.CreatedByUserId) }));
    }

    // ----- Finance -----
    private record Ledger(DateOnly Date, string DocumentType, string DocumentNo, string Narration, int AccountId, decimal Debit, decimal Credit);

    private async Task<List<Ledger>> JournalUpTo(int shopId, DateOnly to)
    {
        var entries = await Db.JournalEntries.AsNoTracking().Include(e => e.Lines).Where(e => e.ShopId == shopId && e.EntryDate <= to)
            .OrderBy(e => e.EntryDate).ThenBy(e => e.Id).ToListAsync();
        return entries.SelectMany(e => e.Lines.Select(l => new Ledger(e.EntryDate, e.DocumentType, e.DocumentNo, e.Narration, l.AccountId, l.Debit, l.Credit))).ToList();
    }

    private async Task<ReportTable> Book(string title, ReportFilter f, params string[] codes)
    {
        var accounts = await Db.Accounts.AsNoTracking().Where(a => codes.Contains(a.Code)).ToDictionaryAsync(a => a.Id, a => a.Name);
        var lines = (await JournalUpTo(f.ShopId, f.To)).Where(l => accounts.ContainsKey(l.AccountId)).ToList();
        var balance = lines.Where(l => l.Date < f.From).Sum(l => l.Debit - l.Credit);
        var rows = new List<object?[]> { new object?[] { f.From, "", "", "Opening balance", null, null, balance } };
        foreach (var l in lines.Where(l => l.Date >= f.From))
            rows.Add(new object?[] { l.Date, accounts[l.AccountId], l.DocumentNo, l.Narration, l.Debit, l.Credit, balance += l.Debit - l.Credit });
        return Table(title, "Date|Account|Document|Details|Received|Paid|Balance", rows, "Bank statement matching is done outside the system in this version.");
    }

    private async Task<ReportTable> ExpenseList(string title, ReportFilter f)
    {
        var rows = await Db.Expenses.AsNoTracking().Where(e => e.ShopId == f.ShopId && e.ExpenseDate >= f.From && e.ExpenseDate <= f.To).OrderBy(e => e.ExpenseDate).ToListAsync();
        return Table(title, "Date|Number|Head|Mode|Details|Amount", rows.Select(e => new object?[] { e.ExpenseDate, e.DocNumber, e.Head, e.Mode.ToString(), e.Narration, e.Amount }));
    }

    private async Task<ReportTable> GrossMargin(string title, ReportFilter f)
    {
        var products = await Products();
        var lines = (await Bills(f)).Where(b => b.Status == DocStatus.Posted).SelectMany(b => b.Lines).ToList();
        return Table(title, "Product|Quantity|Sales (excl. GST)|Cost|Margin|Margin %", lines.GroupBy(l => l.ProductId).Select(g =>
        {
            var sales = g.Sum(l => l.TaxableAmount);
            var cost = g.Sum(l => Rounding.Money(l.BaseQuantity * l.UnitCost));
            return new object?[] { products[g.Key].Name, g.Sum(l => l.BaseQuantity), sales, cost, sales - cost, sales == 0 ? 0 : Rounding.Money((sales - cost) * 100 / sales) };
        }), "Excludes cancelled bills; credit notes are not netted here (see Profit and loss).");
    }

    private async Task<List<(Account Account, decimal Net)>> Balances(int shopId, DateOnly? from, DateOnly to)
    {
        var lines = (await JournalUpTo(shopId, to)).Where(l => from == null || l.Date >= from).ToList();
        var accounts = await Db.Accounts.AsNoTracking().OrderBy(a => a.Code).ToListAsync();
        return accounts.Select(a => (a, lines.Where(l => l.AccountId == a.Id).Sum(l => l.Debit - l.Credit))).ToList();
    }

    private async Task<ReportTable> TrialBalance(string title, ReportFilter f)
    {
        var rows = (await Balances(f.ShopId, null, f.To)).Where(b => b.Net != 0)
            .Select(b => new object?[] { b.Account.Code, b.Account.Name, b.Net > 0 ? b.Net : 0m, b.Net < 0 ? -b.Net : 0m }).ToList();
        rows.Add(new object?[] { "", "Total", rows.Sum(r => (decimal)r[2]!), rows.Sum(r => (decimal)r[3]!) });
        return Table($"{title} as of {f.To:dd-MM-yyyy}", "Code|Account|Debit|Credit", rows);
    }

    private async Task<ReportTable> ProfitLoss(string title, ReportFilter f)
    {
        var balances = (await Balances(f.ShopId, f.From, f.To)).Where(b => b.Account.Type is AccountType.Income or AccountType.Expense && b.Net != 0).ToList();
        var rows = balances.OrderBy(b => b.Account.Type).Select(b => new object?[]
            { b.Account.Type.ToString(), b.Account.Name, b.Account.Type == AccountType.Income ? -b.Net : b.Net }).ToList();
        rows.Add(new object?[] { "", "Net profit", -balances.Sum(b => b.Net) });
        return Table(title, "Type|Account|Amount", rows, "A balance sheet (part of FR-31) is not in this version.");
    }

    // ----- GST -----
    private record TaxRow(DateOnly Date, string Number, string Kind, string Buyer, string Hsn, decimal Rate, decimal Quantity, decimal Taxable, decimal Cgst, decimal Sgst);

    /// <summary>Bills, credit notes and cancellations, each in the period it was posted. This matches the output GST account.</summary>
    private async Task<List<TaxRow>> OutwardAsync(ReportFilter f)
    {
        var rows = (await Bills(f)).SelectMany(b => b.Lines.Select(l => new TaxRow(b.InvoiceDate, b.DocNumber, "Bill", b.BuyerName, l.HsnCode, l.TaxRatePercent,
            l.BaseQuantity, l.TaxableAmount, l.Cgst, l.Sgst))).ToList();
        var cancelled = await Db.SalesInvoices.AsNoTracking().Include(i => i.Lines)
            .Where(b => b.ShopId == f.ShopId && b.CancelledOn >= f.From && b.CancelledOn <= f.To).ToListAsync();
        rows.AddRange(cancelled.SelectMany(b => b.Lines.Select(l => new TaxRow(b.CancelledOn!.Value, b.DocNumber, "Cancellation", b.BuyerName, l.HsnCode,
            l.TaxRatePercent, -l.BaseQuantity, -l.TaxableAmount, -l.Cgst, -l.Sgst))));
        var returns = await Db.SalesReturns.AsNoTracking().Include(r => r.Lines)
            .Where(r => r.ShopId == f.ShopId && r.ReturnDate >= f.From && r.ReturnDate <= f.To).ToListAsync();
        var invoiceIds = returns.Select(r => r.SalesInvoiceId).Distinct().ToList();
        var sources = await Db.SalesInvoices.AsNoTracking().Include(i => i.Lines).Where(i => invoiceIds.Contains(i.Id)).ToDictionaryAsync(i => i.Id);
        rows.AddRange(returns.SelectMany(r => r.Lines.Select(l =>
        {
            var source = sources[r.SalesInvoiceId].Lines.First(x => x.Id == l.SalesInvoiceLineId);
            return new TaxRow(r.ReturnDate, r.DocNumber, "Credit note", sources[r.SalesInvoiceId].BuyerName, source.HsnCode, source.TaxRatePercent,
                -l.BaseQuantity, -l.TaxableAmount, -l.Cgst, -l.Sgst);
        })));
        return rows.OrderBy(r => r.Date).ThenBy(r => r.Number).ToList();
    }

    private async Task<ReportTable> GstSales(string title, ReportFilter f) =>
        Table(title, "Date|Document|Kind|Buyer|HSN|GST %|Taxable|CGST|SGST|Total", (await OutwardAsync(f))
            .GroupBy(r => (r.Date, r.Number, r.Kind, r.Buyer, r.Hsn, r.Rate)).Select(g => new object?[]
            { g.Key.Date, g.Key.Number, g.Key.Kind, g.Key.Buyer, g.Key.Hsn, g.Key.Rate, g.Sum(x => x.Taxable), g.Sum(x => x.Cgst), g.Sum(x => x.Sgst), g.Sum(x => x.Taxable + x.Cgst + x.Sgst) }),
            "GSTR-1 working data. A CA must confirm classification and the treatment of cancellations across tax periods.");

    private async Task<ReportTable> GstHsn(string title, ReportFilter f) =>
        Table(title, "HSN|GST %|Quantity|Taxable|CGST|SGST|Total", (await OutwardAsync(f)).GroupBy(r => (r.Hsn, r.Rate)).OrderBy(g => g.Key.Hsn).Select(g => new object?[]
            { g.Key.Hsn, g.Key.Rate, g.Sum(x => x.Quantity), g.Sum(x => x.Taxable), g.Sum(x => x.Cgst), g.Sum(x => x.Sgst), g.Sum(x => x.Taxable + x.Cgst + x.Sgst) }),
            "Quantity is in each product's base unit; map units to GST unit codes before filing.");

    private async Task<ReportTable> GstPurchases(string title, ReportFilter f)
    {
        var suppliers = await Db.Suppliers.AsNoTracking().ToDictionaryAsync(s => s.Id);
        var returns = await Db.PurchaseReturns.AsNoTracking().Where(r => r.ShopId == f.ShopId && r.ReturnDate >= f.From && r.ReturnDate <= f.To).ToListAsync();
        var rows = (await PurchasesIn(f)).Select(i => new object?[] { i.PostingDate, i.SupplierInvoiceNo, "Purchase", suppliers[i.SupplierId].Name, suppliers[i.SupplierId].Gstin, i.TaxableAmount, i.Cgst, i.Sgst, i.Igst })
            .Concat(returns.Select(r => new object?[] { r.ReturnDate, r.DocNumber, "Debit note", suppliers[r.SupplierId].Name, suppliers[r.SupplierId].Gstin, -r.TaxableAmount, -r.Cgst, -r.Sgst, -r.Igst }));
        return Table(title, "Posted|Document|Kind|Supplier|GSTIN|Taxable|CGST|SGST|IGST", rows, "Check eligibility of input tax credit against GSTR-2B.");
    }

    private async Task<ReportTable> Gstr3B(string title, ReportFilter f)
    {
        var outward = await OutwardAsync(f);
        var inward = await GstPurchases("", f);
        decimal In(int column) => inward.Rows.Sum(r => (decimal)r[column]!);
        var taxed = outward.Where(r => r.Rate > 0).ToList();
        var nil = outward.Where(r => r.Rate == 0).ToList();
        return Table(title, "Item|Taxable value|CGST|SGST|IGST", new[]
        {
            new object?[] { "Outward taxable supplies", taxed.Sum(r => r.Taxable), taxed.Sum(r => r.Cgst), taxed.Sum(r => r.Sgst), 0m },
            new object?[] { "Outward nil-rated or exempt supplies", nil.Sum(r => r.Taxable), 0m, 0m, 0m },
            new object?[] { "Input tax on purchases (net of debit notes)", In(5), In(6), In(7), In(8) }
        }, "Working figures only. Set-off, reverse charge and ineligible credit need a CA's review.");
    }

    // ----- Audit -----
    private async Task<ReportTable> Overrides(string title, ReportFilter f)
    {
        var users = await UserNames();
        var bills = (await Bills(f)).Where(b => b.OverrideReason != null || b.IsBackdated || b.ApprovalRequestId != null);
        return Table(title, "Bill date|Entered at|Bill|User|Backdated|Approval|Override", bills.Select(b => new object?[]
            { b.InvoiceDate, IndiaTime.Local(b.EnteredAtUtc).ToString("dd-MM-yyyy HH:mm"), b.DocNumber, users.GetValueOrDefault(b.CreatedByUserId), b.IsBackdated ? "Yes" : "", b.ApprovalRequestId, b.OverrideReason }));
    }

    private async Task<ReportTable> UserActivity(string title, ReportFilter f)
    {
        var start = IndiaTime.ToUtc(f.From.ToDateTime(TimeOnly.MinValue));
        var end = IndiaTime.ToUtc(f.To.AddDays(1).ToDateTime(TimeOnly.MinValue));
        var shops = p.User.ShopIds.ToList();
        var search = f.Search?.Trim();
        var query = Db.AuditLogs.AsNoTracking().Where(a => a.AtUtc >= start && a.AtUtc < end && (a.ShopId == null || shops.Contains(a.ShopId.Value)));
        if (!string.IsNullOrEmpty(search)) query = query.Where(a => a.EntityName == search || a.UserName == search);
        var rows = await query.OrderByDescending(a => a.Id).Take(2000).ToListAsync();
        return Table(title, "Time (IST)|User|Action|Record|Id|Old values|New values", rows.Select(a => new object?[]
            { IndiaTime.Local(a.AtUtc).ToString("dd-MM-yyyy HH:mm:ss"), a.UserName, a.Action, a.EntityName, a.EntityId, a.OldValues, a.NewValues }),
            "Latest 2000 entries. Search by record type (for example PriceHistory) or user name.");
    }
}
