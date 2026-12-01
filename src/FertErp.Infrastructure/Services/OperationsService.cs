using FertErp.Application;
using FertErp.Domain;
using Microsoft.EntityFrameworkCore;

namespace FertErp.Infrastructure.Services;

public record Dashboard(decimal SalesToday, decimal CollectionsToday, decimal Dues, decimal OverdueDues, int LowStock,
    int NearExpiry, int ExpiredWithStock, int PosPending, int PosMismatch, int PosTreatmentOpen, int PendingApprovals, List<Notification> Alerts);

/// <summary>Dashboard, alerts and file-based PoS reconciliation.</summary>
public class OperationsService(PostingContext p)
{
    private FertDbContext Db => p.Db;

    public async Task<Dashboard> DashboardAsync(int shopId)
    {
        p.User.RequireShop(shopId);
        var today = p.Today;
        var soon = today.AddDays(90);
        var sales = await Db.SalesInvoices.Where(i => i.ShopId == shopId && i.InvoiceDate == today && i.Status == DocStatus.Posted).SumAsync(i => i.TotalAmount);
        var receipts = await Db.Receipts.Where(r => r.ShopId == shopId && r.ReceiptDate == today).SumAsync(r => r.Amount);
        var invoiceIds = Db.SalesInvoices.Where(i => i.ShopId == shopId && i.InvoiceDate == today && i.Status == DocStatus.Posted).Select(i => i.Id);
        var paidNow = await Db.SalesPayments.Where(x => invoiceIds.Contains(x.SalesInvoiceId) && x.Mode != PaymentMode.Credit).SumAsync(x => x.Amount);

        var bills = await Db.SalesInvoices.AsNoTracking().Where(i => i.ShopId == shopId && i.Status == DocStatus.Posted && i.CreditAmount > 0)
            .Select(i => new { i.Id, i.CreditAmount, i.DueDate }).ToListAsync();
        var opening = await Db.OpeningDues.AsNoTracking().Where(d => d.ShopId == shopId).ToListAsync();
        var allocations = await Db.Allocations.AsNoTracking().Where(a => a.ShopId == shopId).ToListAsync();
        var byBill = allocations.Where(a => a.SalesInvoiceId != null).GroupBy(a => a.SalesInvoiceId!.Value).ToDictionary(g => g.Key, g => g.Sum(a => a.Amount));
        var byOpening = allocations.Where(a => a.OpeningDueId != null).GroupBy(a => a.OpeningDueId!.Value).ToDictionary(g => g.Key, g => g.Sum(a => a.Amount));
        var dues = bills.Select(b => (Open: b.CreditAmount - byBill.GetValueOrDefault(b.Id), Due: b.DueDate ?? today))
            .Concat(opening.Select(d => (Open: d.Amount - byOpening.GetValueOrDefault(d.Id), Due: d.DueDate)))
            .Where(x => x.Open > 0).ToList();

        var stock = await StockByProductAsync(shopId);
        var products = await Db.Products.AsNoTracking().Where(x => x.IsActive && x.ReorderLevel > 0).ToListAsync();
        var withStock = Db.StockBalances.Where(s => s.ShopId == shopId && s.Quantity > 0).Select(s => s.BatchId);
        var near = await Db.Batches.CountAsync(b => withStock.Contains(b.Id) && b.ExpiryDate != null && b.ExpiryDate >= today && b.ExpiryDate <= soon);
        var expired = await Db.Batches.CountAsync(b => withStock.Contains(b.Id) && b.ExpiryDate != null && b.ExpiryDate < today);
        var pending = await Db.SalesInvoices.CountAsync(i => i.ShopId == shopId && i.Status == DocStatus.Posted && i.PosStatus == PosStatus.Pending);
        var mismatch = await Db.SalesInvoices.CountAsync(i => i.ShopId == shopId && i.Status == DocStatus.Posted && i.PosStatus == PosStatus.Mismatch);
        var treatment = await Db.SalesInvoices.CountAsync(i => i.ShopId == shopId && i.CancelPosTreatment == PosTreatment.Pending)
            + await Db.SalesReturns.CountAsync(r => r.ShopId == shopId && r.PosTreatment == PosTreatment.Pending);
        var approvals = await Db.ApprovalRequests.CountAsync(a => a.ShopId == shopId && a.Status == WorkflowStatus.Pending)
            + await Db.StockAdjustments.CountAsync(a => a.ShopId == shopId && a.Status == WorkflowStatus.Pending);
        var alerts = await Db.Notifications.AsNoTracking().Where(n => n.ShopId == shopId && !n.IsRead)
            .OrderByDescending(n => n.CreatedAtUtc).Take(20).ToListAsync();
        return new Dashboard(sales, receipts + paidNow, dues.Sum(d => d.Open), dues.Where(d => d.Due < today).Sum(d => d.Open),
            products.Count(x => stock.GetValueOrDefault(x.Id) <= x.ReorderLevel), near, expired, pending, mismatch, treatment, approvals, alerts);
    }

    private async Task<Dictionary<int, decimal>> StockByProductAsync(int shopId) =>
        (await Db.StockBalances.AsNoTracking().Where(s => s.ShopId == shopId).ToListAsync())
        .GroupBy(s => s.ProductId).ToDictionary(g => g.Key, g => g.Sum(s => s.Quantity));

    /// <summary>Run by the background worker. A unique key per alert stops duplicates.</summary>
    public async Task<int> RaiseAlertsAsync()
    {
        var today = p.Today;
        var found = new List<(int Shop, string Kind, string Key, string Message)>();
        foreach (var l in await Db.Licences.AsNoTracking().ToListAsync())
            if (LicenceRules.AlertBucket(l.ValidTo, today) is int days)
                found.Add((l.ShopId, "Licence", $"lic-{l.Id}-{l.ValidTo:yyyyMMdd}-{days}",
                    $"{l.Type} licence {l.Number} " + (days == 0 ? "has expired." : $"expires on {l.ValidTo:dd-MM-yyyy} (within {days} days).")));
        foreach (var c in await Db.SourceCertificates.AsNoTracking().ToListAsync())
            if (LicenceRules.AlertBucket(c.ValidTo, today) is int days)
                found.Add((c.ShopId, "Certificate", $"cert-{c.Id}-{c.ValidTo:yyyyMMdd}-{days}",
                    $"Source certificate {c.Number} " + (days == 0 ? "has expired." : $"expires on {c.ValidTo:dd-MM-yyyy}.")));
        var limit = today.AddDays(90);
        var batches = await Db.Batches.AsNoTracking().Where(b => b.ExpiryDate != null && b.ExpiryDate <= limit).ToListAsync();
        var ids = batches.Select(b => b.Id).ToList();
        var balances = await Db.StockBalances.AsNoTracking().Where(s => s.Quantity > 0 && ids.Contains(s.BatchId)).ToListAsync();
        foreach (var s in balances.GroupBy(s => (s.ShopId, s.BatchId)))
        {
            var b = batches.First(x => x.Id == s.Key.BatchId);
            var gone = b.ExpiryDate < today;
            found.Add((s.Key.ShopId, "Expiry", $"exp-{s.Key.ShopId}-{b.Id}-{(gone ? 0 : 90)}",
                $"Batch {b.BatchNo} " + (gone ? "has expired. Quarantine it." : $"expires on {b.ExpiryDate:dd-MM-yyyy}.")));
        }
        var keys = found.Select(f => f.Key).ToList();
        var known = await Db.Notifications.Where(n => keys.Contains(n.DedupKey)).Select(n => n.DedupKey).ToListAsync();
        var fresh = found.Where(f => !known.Contains(f.Key)).ToList();
        Db.Notifications.AddRange(fresh.Select(f => new Notification { ShopId = f.Shop, Kind = f.Kind, DedupKey = f.Key, Message = f.Message, CreatedAtUtc = p.Now }));
        await Db.SaveChangesAsync();
        return fresh.Count;
    }

    /// <summary>Matches an exported PoS file (columns Reference, Quantity) against bills in a date range.</summary>
    public async Task<(List<PosMatch> Matches, List<string> OnlyOnPos)> ReconcileAsync(int shopId, DateOnly from, DateOnly to, List<PosExportRow> rows)
    {
        p.User.Require(Perm.PosReconcile); p.User.RequireShop(shopId);
        Guard.That(rows.Count > 0, "The PoS file has no rows.");
        var refs = await Db.PosReferences.AsNoTracking().Where(r => r.ShopId == shopId && r.TransactionDate >= from && r.TransactionDate <= to).ToListAsync();
        var ids = refs.Select(r => r.SalesInvoiceId).ToList();
        var invoices = await Db.SalesInvoices.Include(i => i.Lines).Where(i => ids.Contains(i.Id)).ToDictionaryAsync(i => i.Id);
        var erp = refs.Where(r => invoices[r.SalesInvoiceId].Status == DocStatus.Posted)
            .Select(r => new ErpPosRow(r.Reference, r.SalesInvoiceId, invoices[r.SalesInvoiceId].Lines.Where(l => l.IsSubsidised).Sum(l => l.BaseQuantity)));
        var result = PosMatching.Match(erp, rows);
        // A reference already recorded on an older or cancelled bill is not "only on PoS".
        var recorded = await Db.PosReferences.Where(r => r.ShopId == shopId && result.OnlyOnPos.Contains(r.Reference)).Select(r => r.Reference).ToListAsync();
        result.OnlyOnPos.RemoveAll(r => recorded.Contains(r, StringComparer.OrdinalIgnoreCase));
        foreach (var m in result.Matches)
        {
            invoices[m.SalesInvoiceId].PosStatus = m.Status;
            var reference = await Db.PosReferences.FirstAsync(r => r.Reference == m.Reference);
            reference.ReconciliationNote = m.Note;
        }
        await Db.SaveChangesAsync();
        return result;
    }
}
