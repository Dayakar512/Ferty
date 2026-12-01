using FertErp.Application;
using FertErp.Domain;
using Microsoft.EntityFrameworkCore;

namespace FertErp.Infrastructure.Services;

public class PurchaseService(PostingContext p)
{
    private FertDbContext Db => p.Db;

    /// <summary>Goods receipt and supplier invoice in one step (FR-09, FR-10).</summary>
    public Task<PostResult> PostAsync(PurchaseRequest req)
    {
        p.User.Require(Perm.Purchase);
        return p.PostOnceAsync(req.ShopId, req.IdempotencyKey, "Purchase", async () =>
        {
            var today = p.Today;
            await p.EnsureDayOpenAsync(req.ShopId, today);
            var shop = await Db.Shops.AsNoTracking().FirstAsync(s => s.Id == req.ShopId);
            var supplier = await Db.Suppliers.AsNoTracking().FirstOrDefaultAsync(s => s.Id == req.SupplierId && s.IsActive);
            Guard.That(supplier is not null, "Select a supplier.");
            Guard.That(await Db.Godowns.AnyAsync(g => g.Id == req.GodownId && g.ShopId == req.ShopId && g.IsActive && !g.IsQuarantine),
                "Select a godown of this shop.");
            var invoiceNo = req.SupplierInvoiceNo.Trim();
            Guard.That(invoiceNo.Length is > 0 and <= 60, "Enter the supplier's invoice number.");
            Guard.That(!await Db.PurchaseInvoices.AnyAsync(i => i.SupplierId == req.SupplierId && i.SupplierInvoiceNo == invoiceNo),
                "This supplier invoice is already entered.");
            Guard.That(req.InvoiceDate <= today, "The invoice date cannot be in the future.");
            Guard.That(req.Lines.Count is > 0 and <= 200, "Add between 1 and 200 lines.");
            Guard.That(req.Freight >= 0 && req.Loading >= 0 && req.Unloading >= 0, "Charges cannot be negative.");
            Guard.That(Math.Abs(req.RoundOff) <= 1, "Round off must be within 1 rupee.");

            var licences = await Db.Licences.AsNoTracking().Where(l => l.ShopId == req.ShopId).ToListAsync();
            var interState = !string.Equals(supplier!.StateCode, shop.StateCode, StringComparison.OrdinalIgnoreCase);
            var lines = new List<PurchaseInvoiceLine>();
            var splits = new List<TaxSplit>();
            foreach (var input in req.Lines)
            {
                var product = await Db.Products.AsNoTracking().FirstOrDefaultAsync(x => x.Id == input.ProductId && x.IsActive);
                Guard.That(product is not null, "A product is not available.");
                Guard.That(LicenceRules.Permits(licences, product!.Category, today),
                    $"{product.Name}: the shop's {product.Category} licence is not valid.");
                Guard.That(input.Quantity > 0 && input.FreeQuantity >= 0 && input.Rate >= 0, $"{product.Name}: check quantity and rate.");
                Guard.That(Rounding.Qty(input.Quantity) == input.Quantity && Rounding.Qty(input.FreeQuantity) == input.FreeQuantity,
                    $"{product.Name}: use at most 3 decimal places.");
                var batch = await BatchForAsync(product, input, supplier.Id, today);
                var rates = await Db.TaxRates.AsNoTracking().Where(r => r.ProductId == product.Id).ToListAsync();
                var rate = EffectiveDated.On(rates, req.InvoiceDate, r => r.EffectiveFrom);
                Guard.That(rate is not null, $"{product.Name}: no GST rate is set for the invoice date.");
                var split = TaxCalculator.FromExclusive(Rounding.Money(input.Quantity * input.Rate), rate!.RatePercent, interState);
                splits.Add(split);
                lines.Add(new PurchaseInvoiceLine
                {
                    ProductId = product.Id, BatchId = batch.Id, Quantity = input.Quantity, FreeQuantity = input.FreeQuantity,
                    Rate = input.Rate, HsnCode = rate.HsnCode, TaxRatePercent = rate.RatePercent,
                    TaxableAmount = split.Taxable, TaxAmount = split.Tax
                });
            }
            var charges = req.Freight + req.Loading + req.Unloading;
            var allocated = LandedCost.Allocate(lines.Select(l => l.TaxableAmount).ToList(), charges);
            for (var i = 0; i < lines.Count; i++)
            {
                lines[i].LandedCharges = allocated[i];
                lines[i].LandedUnitCost = Rounding.Qty((lines[i].TaxableAmount + allocated[i]) / (lines[i].Quantity + lines[i].FreeQuantity));
            }
            var taxable = lines.Sum(l => l.TaxableAmount);
            var tax = lines.Sum(l => l.TaxAmount);
            var total = taxable + tax + req.RoundOff + (req.ChargesPaidInCash ? 0 : charges);
            var number = await p.NextNumberAsync(req.ShopId, today, "PUR");
            var invoice = new PurchaseInvoice
            {
                ShopId = req.ShopId, GodownId = req.GodownId, SupplierId = supplier.Id, DocNumber = number, SupplierInvoiceNo = invoiceNo,
                InvoiceDate = req.InvoiceDate, PostingDate = today, TaxableAmount = taxable, Cgst = splits.Sum(s => s.Cgst),
                Sgst = splits.Sum(s => s.Sgst), Igst = splits.Sum(s => s.Igst), Freight = req.Freight, Loading = req.Loading,
                Unloading = req.Unloading, ChargesPaidInCash = req.ChargesPaidInCash, RoundOff = req.RoundOff, TotalAmount = total,
                CreatedByUserId = p.User.UserId, CreatedAtUtc = p.Now, Lines = lines
            };
            Db.PurchaseInvoices.Add(invoice);
            await Db.SaveChangesAsync();
            foreach (var l in lines.OrderBy(l => l.BatchId))
                await p.MoveStockAsync(req.ShopId, req.GodownId, l.ProductId, l.BatchId, l.Quantity + l.FreeQuantity, l.LandedUnitCost,
                    MovementType.Purchase, today, "Purchase", invoice.Id, number);
            var journal = new JournalBuilder().Debit(AccountCodes.Inventory, taxable + charges).Debit(AccountCodes.InputGst, tax)
                .Debit(AccountCodes.RoundOff, req.RoundOff).Credit(AccountCodes.Payable, total, supplierId: supplier.Id);
            if (req.ChargesPaidInCash) journal.Credit(AccountCodes.Cash, charges);
            await p.JournalAsync(req.ShopId, today, "Purchase", invoice.Id, number, $"Purchase {invoiceNo} from {supplier.Name}", journal);
            return (invoice.Id, number);
        });
    }

    private async Task<Batch> BatchForAsync(Product product, PurchaseLineInput input, int supplierId, DateOnly today)
    {
        var batchNo = input.BatchNo.Trim().ToUpperInvariant();
        Guard.That(batchNo.Length is > 0 and <= 60, $"{product.Name}: enter the batch or lot number.");
        Guard.That(product.Category is not (CategoryType.Seed or CategoryType.Pesticide or CategoryType.BioInput) || input.ExpiryDate is not null,
            $"{product.Name}: an expiry date is required.");
        Guard.That(input.MfgDate is null || input.ExpiryDate is null || input.MfgDate < input.ExpiryDate, $"{product.Name}: expiry must be after manufacture.");
        Guard.That(!BatchRules.IsExpired(input.ExpiryDate, today), $"{product.Name}: batch {batchNo} has already expired.");
        var batch = await Db.Batches.FirstOrDefaultAsync(b => b.ProductId == product.Id && b.BatchNo == batchNo);
        if (batch is null)
        {
            batch = new Batch
            {
                ProductId = product.Id, BatchNo = batchNo, MfgDate = input.MfgDate, ExpiryDate = input.ExpiryDate,
                Mrp = input.BatchMrp, SupplierId = supplierId
            };
            Db.Batches.Add(batch);
            await Db.SaveChangesAsync();
        }
        else
            Guard.That(batch.ExpiryDate == input.ExpiryDate && (input.BatchMrp is null || batch.Mrp == input.BatchMrp),
                $"{product.Name}: batch {batchNo} exists with a different expiry date or MRP.");
        return batch;
    }

    /// <summary>Purchase return with debit note (FR-12).</summary>
    public Task<PostResult> ReturnAsync(PurchaseReturnRequest req)
    {
        p.User.Require(Perm.PurchaseReturn);
        return p.PostOnceAsync(req.ShopId, req.IdempotencyKey, "PurchaseReturn", async () =>
        {
            var today = p.Today;
            await p.EnsureDayOpenAsync(req.ShopId, today);
            Guard.That(!string.IsNullOrWhiteSpace(req.Reason), "Give a reason for the return.");
            var invoice = await Db.PurchaseInvoices.AsNoTracking().Include(i => i.Lines)
                .FirstOrDefaultAsync(i => i.Id == req.PurchaseInvoiceId && i.ShopId == req.ShopId);
            Guard.That(invoice is not null, "Purchase invoice not found.");
            Guard.That(await Db.Godowns.AnyAsync(g => g.Id == req.GodownId && g.ShopId == req.ShopId), "Select a godown of this shop.");
            var inputs = req.Lines.Where(l => l.BaseQuantity != 0).ToList();
            Guard.That(inputs.Count > 0 && inputs.Select(l => l.SourceLineId).Distinct().Count() == inputs.Count, "Enter the quantities to return.");
            var ids = invoice!.Lines.Select(l => l.Id).ToList();
            var earlier = await Db.PurchaseReturnLines.AsNoTracking().Where(r => ids.Contains(r.PurchaseInvoiceLineId)).ToListAsync();
            var lines = new List<PurchaseReturnLine>();
            var sources = new List<(PurchaseReturnLine Line, PurchaseInvoiceLine Source)>();
            foreach (var input in inputs)
            {
                var source = invoice.Lines.FirstOrDefault(l => l.Id == input.SourceLineId);
                Guard.That(source is not null, "A line does not belong to this invoice.");
                var before = earlier.Where(e => e.PurchaseInvoiceLineId == source!.Id).ToList();
                var beforeQty = before.Sum(e => e.Quantity);
                Guard.That(input.BaseQuantity > 0 && Rounding.Qty(input.BaseQuantity) == input.BaseQuantity &&
                           input.BaseQuantity <= source!.Quantity + source.FreeQuantity - beforeQty, "Return quantity is more than the quantity received.");
                // Paid units are returned before free units, so only paid units carry a debit value.
                var paidBefore = Math.Min(beforeQty, source!.Quantity);
                var paidNow = Math.Min(input.BaseQuantity, source.Quantity - paidBefore);
                var taxable = paidNow == 0 ? 0 : TaxCalculator.Share(source.TaxableAmount, before.Sum(e => e.TaxableAmount), source.Quantity, paidBefore, paidNow);
                var tax = paidNow == 0 ? 0 : TaxCalculator.Share(source.TaxAmount, before.Sum(e => e.TaxAmount), source.Quantity, paidBefore, paidNow);
                var line = new PurchaseReturnLine
                {
                    PurchaseInvoiceLineId = source.Id, BatchId = source.BatchId, GodownId = req.GodownId,
                    Quantity = input.BaseQuantity, TaxableAmount = taxable, TaxAmount = tax
                };
                lines.Add(line);
                sources.Add((line, source));
            }
            var value = lines.Sum(l => l.TaxableAmount);
            var taxTotal = lines.Sum(l => l.TaxAmount);
            var interState = invoice.Igst > 0;
            var cgst = interState ? 0 : Rounding.Money(taxTotal / 2);
            var number = await p.NextNumberAsync(req.ShopId, today, "DBN");
            var note = new PurchaseReturn
            {
                ShopId = req.ShopId, PurchaseInvoiceId = invoice.Id, SupplierId = invoice.SupplierId, DocNumber = number, ReturnDate = today,
                Reason = req.Reason.Trim(), TaxableAmount = value, Cgst = cgst, Sgst = interState ? 0 : taxTotal - cgst,
                Igst = interState ? taxTotal : 0, TotalAmount = value + taxTotal, CreatedByUserId = p.User.UserId, Lines = lines
            };
            Db.PurchaseReturns.Add(note);
            await Db.SaveChangesAsync();
            var cost = 0m;
            foreach (var (line, source) in sources.OrderBy(s => s.Line.BatchId))
            {
                await p.MoveStockAsync(req.ShopId, req.GodownId, source.ProductId, line.BatchId, -line.Quantity, source.LandedUnitCost,
                    MovementType.PurchaseReturn, today, "PurchaseReturn", note.Id, number);
                cost += Rounding.Money(line.Quantity * source.LandedUnitCost);
            }
            var journal = new JournalBuilder().Debit(AccountCodes.Payable, note.TotalAmount, supplierId: invoice.SupplierId)
                .Credit(AccountCodes.InputGst, taxTotal).Credit(AccountCodes.Inventory, cost)
                .Debit(AccountCodes.StockLoss, cost - value);   // landed charges that the supplier does not refund
            await p.JournalAsync(req.ShopId, today, "PurchaseReturn", note.Id, number, $"Debit note against {invoice.DocNumber}", journal);
            return (note.Id, number);
        });
    }

    public Task<PostResult> ClaimSchemeAsync(int shopId, string key, int supplierId, string scheme, decimal amount)
    {
        p.User.Require(Perm.PurchaseReturn);
        return p.PostOnceAsync(shopId, key, "SchemeClaim", async () =>
        {
            Guard.That(amount > 0 && !string.IsNullOrWhiteSpace(scheme), "Enter the scheme and amount.");
            Guard.That(await Db.Suppliers.AnyAsync(s => s.Id == supplierId), "Select a supplier.");
            await p.EnsureDayOpenAsync(shopId, p.Today);
            var claim = new SchemeClaim { ShopId = shopId, SupplierId = supplierId, SchemeName = scheme.Trim(), ClaimDate = p.Today, Amount = Rounding.Money(amount) };
            Db.SchemeClaims.Add(claim);
            await Db.SaveChangesAsync();
            var no = $"SCH-{claim.Id}";
            await p.JournalAsync(shopId, p.Today, "SchemeClaim", claim.Id, no, scheme,
                new JournalBuilder().Debit(AccountCodes.SchemeReceivable, claim.Amount, supplierId: supplierId).Credit(AccountCodes.SchemeIncome, claim.Amount));
            return (claim.Id, no);
        });
    }

    /// <summary>adjustPayable true means a supplier credit note; false means money received in the bank.</summary>
    public Task<PostResult> SettleSchemeAsync(int shopId, string key, int claimId, bool adjustPayable)
    {
        p.User.Require(Perm.Payments);
        return p.PostOnceAsync(shopId, key, "SchemeSettle", async () =>
        {
            var claim = await Db.SchemeClaims.FirstOrDefaultAsync(c => c.Id == claimId && c.ShopId == shopId && c.Status == ClaimStatus.Claimed);
            Guard.That(claim is not null, "This claim is not open.");
            await p.EnsureDayOpenAsync(shopId, p.Today);
            claim!.Status = ClaimStatus.Received; claim.SettledDate = p.Today;
            var no = $"SCH-{claim.Id}";
            var journal = new JournalBuilder().Credit(AccountCodes.SchemeReceivable, claim.Amount, supplierId: claim.SupplierId);
            if (adjustPayable) journal.Debit(AccountCodes.Payable, claim.Amount, supplierId: claim.SupplierId);
            else journal.Debit(AccountCodes.Bank, claim.Amount);
            await p.JournalAsync(shopId, p.Today, "SchemeSettle", claim.Id, no, "Scheme claim settled", journal);
            return (claim.Id, no);
        });
    }
}
