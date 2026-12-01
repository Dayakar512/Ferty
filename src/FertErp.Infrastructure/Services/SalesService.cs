using System.Text.Json;
using FertErp.Application;
using FertErp.Domain;
using Microsoft.EntityFrameworkCore;

namespace FertErp.Infrastructure.Services;

public class SalesService(PostingContext p)
{
    private FertDbContext Db => p.Db;

    public Task<PostResult> PostAsync(SaleRequest req)
    {
        p.User.Require(Perm.Sale);
        return p.PostOnceAsync(req.ShopId, req.IdempotencyKey, "Sale", () => PostCoreAsync(req));
    }

    private async Task<(int, string)> PostCoreAsync(SaleRequest req)
    {
        Guard.That(req.Lines.Count is > 0 and <= 100, "Add between 1 and 100 lines.");
        var today = p.Today;
        var date = req.InvoiceDate ?? today;
        Guard.That(date <= today, "A bill cannot be dated in the future.");
        var posRef = req.PosReference?.Trim();
        var backdated = date < today;
        // Late entry is allowed for a sale that already succeeded on the PoS, or by an approver.
        Guard.That(!backdated || !string.IsNullOrEmpty(posRef) || p.User.Has(Perm.Approve),
            "Only a manager can enter a backdated bill that has no PoS reference.");
        await p.EnsureDayOpenAsync(req.ShopId, date);
        var year = await p.FinancialYearAsync(date);
        var shop = await Db.Shops.AsNoTracking().FirstAsync(s => s.Id == req.ShopId);
        Privacy.RejectAadhaar(req.BuyerName, posRef, req.BookingRef, req.OverrideReason);

        Farmer? farmer = null;
        if (req.FarmerId is int farmerId)
        {
            Guard.That(await p.Sql.LockFarmerAsync(Db, farmerId), "Farmer not found.");
            farmer = await Db.Farmers.AsNoTracking().FirstAsync(f => f.Id == farmerId);
        }

        var productIds = req.Lines.Select(l => l.ProductId).Distinct().ToList();
        var batchIds = req.Lines.Select(l => l.BatchId).Distinct().ToList();
        var products = await Db.Products.AsNoTracking().Where(x => productIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id);
        var batches = await Db.Batches.AsNoTracking().Where(x => batchIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id);
        var godowns = await Db.Godowns.AsNoTracking().Where(g => g.ShopId == req.ShopId && g.IsActive).ToDictionaryAsync(g => g.Id);
        var holds = await Db.BatchHolds.AsNoTracking().Where(h => batchIds.Contains(h.BatchId) && h.ReleasedAtUtc == null).ToListAsync();
        var licences = await Db.Licences.AsNoTracking().Where(l => l.ShopId == req.ShopId).ToListAsync();
        var rates = await Db.TaxRates.AsNoTracking().Where(r => productIds.Contains(r.ProductId)).ToListAsync();
        var prices = await Db.PriceHistory.AsNoTracking().Where(r => productIds.Contains(r.ProductId)).ToListAsync();
        var units = await Db.UnitConversions.AsNoTracking().Where(u => productIds.Contains(u.ProductId)).ToListAsync();

        var lines = new List<SalesInvoiceLine>();
        foreach (var input in req.Lines)
        {
            Guard.That(products.TryGetValue(input.ProductId, out var product) && product.IsActive, "A product is not available.");
            Guard.That(batches.TryGetValue(input.BatchId, out var batch) && batch.ProductId == product!.Id,
                $"{product!.Name}: choose a batch of this product.");
            Guard.That(godowns.TryGetValue(input.GodownId, out var godown), "The godown does not belong to this shop.");
            var blocked = BatchRules.BlockReason(batch!, holds.Where(h => h.BatchId == batch!.Id), godown!.IsQuarantine, today);
            Guard.That(blocked is null, blocked ?? "");
            Guard.That(LicenceRules.Permits(licences, product!.Category, date),
                $"{product.Name}: the shop's {product.Category} licence is not valid on {date:dd-MM-yyyy}.");

            var unitName = string.IsNullOrWhiteSpace(input.UnitName) ? product.BaseUnit : input.UnitName.Trim();
            var unitsPerBase = 1m;
            if (!unitName.Equals(product.BaseUnit, StringComparison.OrdinalIgnoreCase))
            {
                var unit = units.FirstOrDefault(u => u.ProductId == product.Id && u.UnitName.Equals(unitName, StringComparison.OrdinalIgnoreCase));
                Guard.That(unit is not null, $"{product.Name}: unit '{unitName}' is not set up.");
                unitsPerBase = unit!.UnitsPerBase;
            }
            var baseQty = PriceRules.ToBaseQuantity(input.Quantity, unitsPerBase, product.Name);
            PriceRules.CheckQuantity(input.Quantity, baseQty, product.AllowLooseSale, product.Name);

            var price = EffectiveDated.On(prices.Where(x => x.ProductId == product.Id), date, x => x.EffectiveFrom);
            Guard.That(price is not null, $"{product.Name}: no price is set for this date.");
            var maxUnit = PriceRules.MaxUnitPrice(PriceRules.MaxBasePrice(price!, batch!.Mrp), unitsPerBase);
            Guard.That(input.UnitPrice > 0 && input.UnitPrice == Rounding.Money(input.UnitPrice), $"{product.Name}: enter a valid price.");
            Guard.That(input.UnitPrice <= maxUnit, $"{product.Name}: price {input.UnitPrice:N2} is above the maximum {maxUnit:N2} per {unitName}.");
            var rate = EffectiveDated.On(rates.Where(x => x.ProductId == product.Id), date, x => x.EffectiveFrom);
            Guard.That(rate is not null, $"{product.Name}: no GST rate is set for this date.");

            var gross = Rounding.Money(input.Quantity * input.UnitPrice);
            Guard.That(input.Discount >= 0 && input.Discount < gross && input.Discount == Rounding.Money(input.Discount),
                $"{product.Name}: the discount is not valid.");
            var split = TaxCalculator.FromInclusive(gross - input.Discount, rate!.RatePercent);
            lines.Add(new SalesInvoiceLine
            {
                ProductId = product.Id, BatchId = batch.Id, GodownId = godown.Id, UnitName = unitName, UnitsPerBase = unitsPerBase,
                Quantity = input.Quantity, BaseQuantity = baseQty, UnitPrice = input.UnitPrice, MaxUnitPrice = maxUnit,
                DiscountAmount = input.Discount, HsnCode = rate.HsnCode, TaxRatePercent = rate.RatePercent,
                TaxableAmount = split.Taxable, Cgst = split.Cgst, Sgst = split.Sgst, LineTotal = split.Total,
                UnitCost = await p.UnitCostAsync(req.ShopId, batch.Id), IsSubsidised = product.IsSubsidised
            });
        }

        // ----- Subsidised sale checks -----
        var subsidised = lines.Where(l => l.IsSubsidised).ToList();
        FertilizerBooking? booking = null;
        var posDate = req.PosTransactionDate ?? date;
        if (subsidised.Count > 0)
        {
            Guard.That(farmer is not null, "Select the farmer for a subsidised sale.");
            Guard.That(!string.IsNullOrEmpty(posRef),
                "Complete the sale on the government PoS and enter its reference. If PoS authentication fails, hold the bill.");
            Guard.That(posDate <= today && posDate <= date, "The PoS date cannot be after the bill date.");
            if (subsidised.Any(l => products[l.ProductId].RequiresBooking))
            {
                var bookingRef = req.BookingRef?.Trim();
                booking = await Db.FertilizerBookings.FirstOrDefaultAsync(b => b.ShopId == req.ShopId && b.BookingRef == bookingRef);
                Guard.That(booking is not null && booking.FarmerId == farmer!.Id, "Enter a booking ID recorded for this farmer.");
                Guard.That(booking!.SalesInvoiceId is null, "This booking has already been used.");
                // A late entry is checked against the PoS date; a live sale against the current time.
                var expired = posDate < today ? IndiaTime.Today(booking.ExpiresAtUtc) < posDate : booking.ExpiresAtUtc < p.Now;
                Guard.That(!expired, "The booking has expired.");
            }
            await CheckLimitsAsync(shop, farmer!, date, subsidised, products);
        }
        if (!string.IsNullOrEmpty(posRef))
        {
            Guard.That(subsidised.Count > 0, "A PoS reference applies only to a bill with subsidised products.");
            Guard.That(posRef.Length <= 60, "The PoS reference is too long.");
            Guard.That(!await Db.PosReferences.AnyAsync(r => r.Reference == posRef),
                $"PoS reference {posRef} is already recorded on another bill.");
        }

        // ----- Payments, discount and credit authority -----
        var total = lines.Sum(l => l.LineTotal);
        Guard.That(req.Payments.All(x => x.Amount > 0 && x.Amount == Rounding.Money(x.Amount) && Enum.IsDefined(x.Mode)),
            "Payment amounts are not valid.");
        Guard.That(req.Payments.Sum(x => x.Amount) == total, $"Payments must add up to {total:N2}.");
        var credit = req.Payments.Where(x => x.Mode == PaymentMode.Credit).Sum(x => x.Amount);
        Guard.That(credit == 0 || farmer is not null, "Credit sales need a farmer.");

        var discount = lines.Sum(l => l.DiscountAmount);
        var gross_ = total + discount;
        var needsDiscount = p.User.Role != UserRole.Owner && discount > Rounding.Money(gross_ * p.User.MaxDiscountPercent / 100m);
        var creditCheck = new CreditCheck(false, false);
        var due = 0m;
        if (credit > 0)
        {
            due = await p.FarmerBalanceAsync(farmer!.Id);
            var overdue = (await p.OpenItemsAsync(farmer.Id)).Any(i => i.Due < today);
            creditCheck = CreditRules.Evaluate(farmer.CreditLimit, due, credit, overdue);
        }

        ApprovalRequest? approval = null;
        if (req.ApprovalId is int approvalId)
        {
            approval = await Db.ApprovalRequests.FirstOrDefaultAsync(a => a.Id == approvalId && a.ShopId == req.ShopId);
            Guard.That(approval is not null && approval.Status == WorkflowStatus.Approved && approval.PayloadHash == req.ApprovalHash(),
                "The approval does not match this bill, or it was already used.");
        }
        string? overrideReason = null;
        if (creditCheck.NeedsOverride)
        {
            var message = creditCheck.Describe(farmer!.CreditLimit, due, credit);
            if (approval?.Type == ApprovalType.CreditOverride) overrideReason = $"{message} Approved: {approval.Reason}";
            else
            {
                Guard.That(p.User.Has(Perm.CreditOverride) && !string.IsNullOrWhiteSpace(req.OverrideReason),
                    message + " The owner must override with a reason, or approve this bill.");
                overrideReason = $"{message} Override: {req.OverrideReason!.Trim()}";
            }
        }
        // An owner's credit approval also covers the discount on the same bill.
        Guard.That(!needsDiscount || approval is not null, $"The discount is above your {p.User.MaxDiscountPercent:0.##}% limit. Hold the bill and request approval.");
        if (approval is not null) approval.Status = WorkflowStatus.Used;

        var (season, seasonYear) = SeasonCalendar.For(date);
        DateOnly? dueDate = null;
        if (credit > 0)
        {
            dueDate = req.DueDate ?? SeasonCalendar.DueDate(date);
            Guard.That(dueDate >= date, "The due date cannot be before the bill date.");
        }
        var number = await p.NextNumberAsync(req.ShopId, date, "INV");
        var invoice = new SalesInvoice
        {
            ShopId = req.ShopId, FinancialYearId = year.Id, DocNumber = number, InvoiceDate = date, EnteredAtUtc = p.Now,
            FarmerId = farmer?.Id,
            BuyerName = farmer?.Name ?? (string.IsNullOrWhiteSpace(req.BuyerName) ? "Walk-in customer" : req.BuyerName.Trim()),
            BuyerMobile = farmer?.Mobile ?? req.BuyerMobile, Season = season, SeasonYear = seasonYear, DueDate = dueDate,
            GrossAmount = gross_, DiscountAmount = discount, TaxableAmount = lines.Sum(l => l.TaxableAmount),
            Cgst = lines.Sum(l => l.Cgst), Sgst = lines.Sum(l => l.Sgst), TotalAmount = total, CreditAmount = credit,
            PosStatus = subsidised.Count > 0 ? PosStatus.Pending : PosStatus.NotRequired, BookingRef = booking?.BookingRef,
            IsBackdated = backdated, OverrideReason = overrideReason, ApprovalRequestId = approval?.Id,
            CreatedByUserId = p.User.UserId, Lines = lines,
            Payments = req.Payments.Select(x => new SalesPayment { Mode = x.Mode, Amount = x.Amount, Reference = x.Reference }).ToList()
        };
        Db.SalesInvoices.Add(invoice);
        await Db.SaveChangesAsync();

        // A stable order of stock updates avoids deadlocks.
        foreach (var l in lines.OrderBy(l => l.BatchId).ThenBy(l => l.GodownId))
            await p.MoveStockAsync(req.ShopId, l.GodownId, l.ProductId, l.BatchId, -l.BaseQuantity, l.UnitCost,
                MovementType.Sale, date, "Sale", invoice.Id, number);

        var journal = new JournalBuilder();
        foreach (var payment in invoice.Payments)
            journal.Debit(AccountCodes.ForMode(payment.Mode), payment.Amount, payment.Mode == PaymentMode.Credit ? farmer!.Id : null);
        var cost = lines.Sum(l => Rounding.Money(l.BaseQuantity * l.UnitCost));
        journal.Credit(AccountCodes.Sales, invoice.TaxableAmount).Credit(AccountCodes.OutputGst, invoice.Cgst + invoice.Sgst)
               .Debit(AccountCodes.Cogs, cost).Credit(AccountCodes.Inventory, cost);
        await p.JournalAsync(req.ShopId, date, "Sale", invoice.Id, number, $"Sale to {invoice.BuyerName}", journal);

        if (subsidised.Count > 0)
            Db.PosReferences.Add(new PosReference { ShopId = req.ShopId, Reference = posRef!, SalesInvoiceId = invoice.Id, TransactionDate = posDate, RecordedAtUtc = p.Now });
        if (booking is not null) booking.SalesInvoiceId = invoice.Id;
        if (credit > 0) await ApplyAdvancesAsync(invoice);
        if (req.HeldBillId is int heldId)
        {
            var held = await Db.HeldBills.FirstOrDefaultAsync(h => h.Id == heldId && h.ShopId == req.ShopId);
            if (held is not null) Db.HeldBills.Remove(held);
        }
        return (invoice.Id, number);
    }

    /// <summary>A local pre-check only: sales made at other businesses are not known here.</summary>
    private async Task CheckLimitsAsync(Shop shop, Farmer farmer, DateOnly date, List<SalesInvoiceLine> lines, Dictionary<int, Product> products)
    {
        var rules = await Db.PurchaseLimitRules.AsNoTracking()
            .Where(r => r.StateCode == shop.StateCode && r.EffectiveFrom <= date && (r.EffectiveTo == null || r.EffectiveTo >= date))
            .ToListAsync();
        foreach (var rule in rules)
        {
            bool Applies(Product product) => rule.ProductId is not null ? rule.ProductId == product.Id : rule.Category == product.Category;
            var now = lines.Where(l => Applies(products[l.ProductId])).Sum(l => l.BaseQuantity);
            if (now == 0) continue;
            var (start, end) = PurchaseLimits.Window(rule, date);
            var invoices = await Db.SalesInvoices.AsNoTracking().Include(i => i.Lines)
                .Where(i => i.FarmerId == farmer.Id && i.Status == DocStatus.Posted && i.InvoiceDate >= start && i.InvoiceDate <= end)
                .ToListAsync();
            var earlier = invoices.SelectMany(i => i.Lines).Where(l => l.IsSubsidised).ToList();
            var ids = earlier.Select(l => l.ProductId).Distinct().ToList();
            var earlierProducts = await Db.Products.AsNoTracking().Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id);
            var counted = earlier.Where(l => Applies(earlierProducts[l.ProductId])).ToList();
            var lineIds = counted.Select(l => l.Id).ToList();
            var returned = await Db.SalesReturnLines.Where(r => lineIds.Contains(r.SalesInvoiceLineId)).SumAsync(r => r.BaseQuantity);
            var bought = counted.Sum(l => l.BaseQuantity) - returned;
            var allowed = PurchaseLimits.Allowed(rule, farmer.LandAcres);
            Guard.That(bought + now <= allowed,
                $"Purchase limit '{rule.Description}': allowed {allowed:0.###}, already bought {bought:0.###}, this bill {now:0.###}.");
        }
    }

    /// <summary>Uses money the farmer already paid in advance to settle a new credit bill.</summary>
    private async Task ApplyAdvancesAsync(SalesInvoice invoice)
    {
        var farmerId = invoice.FarmerId!.Value;
        var open = invoice.CreditAmount;
        var allocations = await Db.Allocations.AsNoTracking().Where(a => a.FarmerId == farmerId).ToListAsync();
        var receipts = await Db.Receipts.AsNoTracking().Where(r => r.FarmerId == farmerId && r.ShopId == invoice.ShopId).OrderBy(r => r.ReceiptDate).ToListAsync();
        var returns = await Db.SalesReturns.AsNoTracking().Where(r => r.FarmerIdSnapshot == farmerId && r.ShopId == invoice.ShopId && r.AdvanceAmount > 0).ToListAsync();
        var sources = receipts.Select(r => (ReceiptId: (int?)r.Id, ReturnId: (int?)null,
                Unused: r.Amount - allocations.Where(a => a.ReceiptId == r.Id).Sum(a => a.Amount)))
            .Concat(returns.Select(r => (ReceiptId: (int?)null, ReturnId: (int?)r.Id,
                Unused: r.AdvanceAmount - allocations.Where(a => a.SalesReturnId == r.Id && a.Kind != AllocationKind.SalesReturn).Sum(a => a.Amount))));
        foreach (var source in sources)
        {
            if (open <= 0) break;
            var use = Math.Min(open, source.Unused);
            if (use <= 0) continue;
            Db.Allocations.Add(new Allocation
            {
                ShopId = invoice.ShopId, FarmerId = farmerId, SalesInvoiceId = invoice.Id, ReceiptId = source.ReceiptId,
                SalesReturnId = source.ReturnId, Kind = AllocationKind.Receipt, Amount = use, AllocationDate = invoice.InvoiceDate
            });
            open -= use;
        }
    }

    // ----- Held bills (FR-19) -----
    public async Task<int> HoldAsync(SaleRequest req, string label)
    {
        p.User.Require(Perm.Sale); p.User.RequireShop(req.ShopId);
        Privacy.RejectAadhaar(label, req.BuyerName, req.PosReference, req.BookingRef);
        var held = req.HeldBillId is int id ? await Db.HeldBills.FirstOrDefaultAsync(h => h.Id == id && h.ShopId == req.ShopId) : null;
        if (held is null) Db.HeldBills.Add(held = new HeldBill { ShopId = req.ShopId, CreatedByUserId = p.User.UserId, CreatedAtUtc = p.Now });
        held.Label = string.IsNullOrWhiteSpace(label) ? $"Held {IndiaTime.Local(p.Now):HH:mm}" : label.Trim();
        held.PayloadJson = JsonSerializer.Serialize(req);
        await Db.SaveChangesAsync();
        return held.Id;
    }

    // ----- Cancellation (FR-36, BR-06) -----
    public async Task<int> RequestCancellationAsync(int shopId, int invoiceId, string reason)
    {
        p.User.Require(Perm.SaleCancelRequest); p.User.RequireShop(shopId);
        Guard.That(!string.IsNullOrWhiteSpace(reason), "Give a reason for the cancellation.");
        var invoice = await Db.SalesInvoices.FirstOrDefaultAsync(i => i.Id == invoiceId && i.ShopId == shopId);
        Guard.That(invoice is { Status: DocStatus.Posted }, "Only a posted bill can be cancelled.");
        Guard.That(!await Db.ApprovalRequests.AnyAsync(a => a.Type == ApprovalType.SaleCancellation && a.ReferenceId == invoiceId && a.Status == WorkflowStatus.Pending),
            "A cancellation request is already waiting.");
        var request = new ApprovalRequest
        {
            ShopId = shopId, Type = ApprovalType.SaleCancellation, ReferenceId = invoiceId, Reason = reason.Trim(),
            Summary = $"Cancel bill {invoice!.DocNumber} of {invoice.TotalAmount:N2}", RequestedByUserId = p.User.UserId, RequestedAtUtc = p.Now
        };
        Db.ApprovalRequests.Add(request);
        await Db.SaveChangesAsync();
        return request.Id;
    }

    /// <summary>Reverses stock, accounts and settlements. Called only from an approved request.</summary>
    internal Task<PostResult> CancelApprovedAsync(int shopId, int approvalId, string? note) =>
        p.PostOnceAsync(shopId, $"approval-{approvalId}", "SaleCancel", async () =>
        {
            var approval = await Db.ApprovalRequests.FirstAsync(a => a.Id == approvalId && a.ShopId == shopId);
            Guard.That(approval.Status == WorkflowStatus.Pending, "This request was already decided.");
            var invoice = await Db.SalesInvoices.Include(i => i.Lines).Include(i => i.Payments)
                .FirstAsync(i => i.Id == approval.ReferenceId && i.ShopId == shopId);
            Guard.That(invoice.Status == DocStatus.Posted, "The bill is already cancelled.");
            Guard.That(!await Db.SalesReturns.AnyAsync(r => r.SalesInvoiceId == invoice.Id), "A bill with returns cannot be cancelled.");
            var today = p.Today;
            await p.EnsureDayOpenAsync(shopId, today);
            if (invoice.FarmerId is int f) await p.Sql.LockFarmerAsync(Db, f);

            foreach (var l in invoice.Lines.OrderBy(l => l.BatchId))
                await p.MoveStockAsync(shopId, l.GodownId, l.ProductId, l.BatchId, l.BaseQuantity, l.UnitCost,
                    MovementType.SaleCancel, today, "SaleCancel", invoice.Id, invoice.DocNumber);
            var journal = new JournalBuilder();
            foreach (var payment in invoice.Payments)
                journal.Credit(AccountCodes.ForMode(payment.Mode), payment.Amount, payment.Mode == PaymentMode.Credit ? invoice.FarmerId : null);
            var cost = invoice.Lines.Sum(l => Rounding.Money(l.BaseQuantity * l.UnitCost));
            journal.Debit(AccountCodes.Sales, invoice.TaxableAmount).Debit(AccountCodes.OutputGst, invoice.Cgst + invoice.Sgst)
                   .Credit(AccountCodes.Cogs, cost).Debit(AccountCodes.Inventory, cost);
            await p.JournalAsync(shopId, today, "SaleCancel", invoice.Id, invoice.DocNumber, $"Cancellation: {approval.Reason}", journal);

            // Money already applied to this bill becomes an advance again.
            var applied = await Db.Allocations.AsNoTracking().Where(a => a.SalesInvoiceId == invoice.Id).ToListAsync();
            foreach (var group in applied.GroupBy(a => new { a.ReceiptId, a.SalesReturnId }))
                if (group.Sum(a => a.Amount) is var amount && amount != 0)
                    Db.Allocations.Add(new Allocation
                    {
                        ShopId = shopId, FarmerId = invoice.FarmerId!.Value, SalesInvoiceId = invoice.Id, ReceiptId = group.Key.ReceiptId,
                        SalesReturnId = group.Key.SalesReturnId, Kind = AllocationKind.Reversal, Amount = -amount, AllocationDate = today
                    });
            invoice.Status = DocStatus.Cancelled;
            invoice.CancelledAtUtc = p.Now;
            invoice.CancelledOn = today;
            invoice.CancelReason = approval.Reason;
            invoice.CancelPosTreatment = invoice.Lines.Any(l => l.IsSubsidised) ? PosTreatment.Pending : PosTreatment.NotRequired;
            approval.Status = WorkflowStatus.Approved;
            approval.DecidedByUserId = p.User.UserId;
            approval.DecidedAtUtc = p.Now;
            approval.DecisionNote = note;
            return (invoice.Id, invoice.DocNumber);
        });

    // ----- Sales return / credit note (FR-23) -----
    public Task<PostResult> ReturnAsync(SalesReturnRequest req)
    {
        p.User.Require(Perm.SaleReturn);
        return p.PostOnceAsync(req.ShopId, req.IdempotencyKey, "SalesReturn", async () =>
        {
            var today = p.Today;
            await p.EnsureDayOpenAsync(req.ShopId, today);
            Guard.That(!string.IsNullOrWhiteSpace(req.Reason), "Give a reason for the return.");
            var invoice = await Db.SalesInvoices.AsNoTracking().Include(i => i.Lines)
                .FirstOrDefaultAsync(i => i.Id == req.SalesInvoiceId && i.ShopId == req.ShopId);
            Guard.That(invoice is { Status: DocStatus.Posted }, "Returns need a posted bill of this shop.");
            if (invoice!.FarmerId is int f) await p.Sql.LockFarmerAsync(Db, f);
            var inputs = req.Lines.Where(l => l.BaseQuantity != 0).ToList();
            Guard.That(inputs.Count > 0 && inputs.Select(l => l.SourceLineId).Distinct().Count() == inputs.Count, "Enter the quantities to return.");
            var lineIds = invoice.Lines.Select(l => l.Id).ToList();
            var earlier = await Db.SalesReturnLines.AsNoTracking().Where(r => lineIds.Contains(r.SalesInvoiceLineId)).ToListAsync();
            var quarantine = await Db.Godowns.AsNoTracking().FirstOrDefaultAsync(g => g.ShopId == req.ShopId && g.IsQuarantine && g.IsActive);

            var lines = new List<SalesReturnLine>();
            var costs = new List<(SalesReturnLine Line, SalesInvoiceLine Source)>();
            foreach (var input in inputs)
            {
                var source = invoice.Lines.FirstOrDefault(l => l.Id == input.SourceLineId);
                Guard.That(source is not null, "A line does not belong to this bill.");
                var before = earlier.Where(e => e.SalesInvoiceLineId == source!.Id).ToList();
                var beforeQty = before.Sum(e => e.BaseQuantity);
                Guard.That(input.BaseQuantity > 0 && Rounding.Qty(input.BaseQuantity) == input.BaseQuantity &&
                           input.BaseQuantity <= source!.BaseQuantity - beforeQty, "Return quantity is more than the quantity left on the bill.");
                decimal Share(decimal original, decimal done) =>
                    TaxCalculator.Share(original, done, source!.BaseQuantity, beforeQty, input.BaseQuantity);
                var taxable = Share(source!.TaxableAmount, before.Sum(e => e.TaxableAmount));
                var cgst = Share(source.Cgst, before.Sum(e => e.Cgst));
                var sgst = Share(source.Sgst, before.Sum(e => e.Sgst));
                Guard.That(input.Condition == ReturnCondition.Saleable || quarantine is not null, "Create a quarantine godown first.");
                var line = new SalesReturnLine
                {
                    SalesInvoiceLineId = source.Id, BatchId = source.BatchId, BaseQuantity = input.BaseQuantity, Condition = input.Condition,
                    GodownId = input.Condition == ReturnCondition.Saleable ? source.GodownId : quarantine!.Id,
                    TaxableAmount = taxable, Cgst = cgst, Sgst = sgst, LineTotal = taxable + cgst + sgst
                };
                lines.Add(line);
                costs.Add((line, source));
            }
            var total = lines.Sum(l => l.LineTotal);
            var openOnBill = 0m;
            if (invoice.FarmerId is int farmerId)
                openOnBill = (await p.OpenItemsAsync(farmerId)).Where(i => i.SalesInvoiceId == invoice.Id).Sum(i => i.Open);
            var adjust = Math.Min(total, openOnBill);
            var rest = total - adjust;
            var advance = req.RefundMode == PaymentMode.Credit ? rest : 0;
            Guard.That(advance == 0 || invoice.FarmerId is not null, "A walk-in customer must be refunded.");
            var refund = rest - advance;

            var number = await p.NextNumberAsync(req.ShopId, today, "CRN");
            var note = new SalesReturn
            {
                ShopId = req.ShopId, SalesInvoiceId = invoice.Id, DocNumber = number, ReturnDate = today, Reason = req.Reason.Trim(),
                TaxableAmount = lines.Sum(l => l.TaxableAmount), Cgst = lines.Sum(l => l.Cgst), Sgst = lines.Sum(l => l.Sgst),
                TotalAmount = total, DueAdjusted = adjust, RefundAmount = refund, AdvanceAmount = advance,
                FarmerIdSnapshot = invoice.FarmerId ?? 0, RefundMode = refund > 0 ? req.RefundMode : null,
                PosTreatment = costs.Any(c => c.Source.IsSubsidised) ? PosTreatment.Pending : PosTreatment.NotRequired,
                CreatedByUserId = p.User.UserId, Lines = lines
            };
            Db.SalesReturns.Add(note);
            await Db.SaveChangesAsync();

            var totalCost = 0m;
            foreach (var (line, source) in costs.OrderBy(c => c.Line.BatchId))
            {
                await p.MoveStockAsync(req.ShopId, line.GodownId, source.ProductId, line.BatchId, line.BaseQuantity, source.UnitCost,
                    MovementType.SaleReturn, today, "SalesReturn", note.Id, number);
                totalCost += Rounding.Money(line.BaseQuantity * source.UnitCost);
            }
            var journal = new JournalBuilder().Debit(AccountCodes.Sales, note.TaxableAmount).Debit(AccountCodes.OutputGst, note.Cgst + note.Sgst)
                .Credit(AccountCodes.Receivable, adjust + advance, invoice.FarmerId)
                .Debit(AccountCodes.Inventory, totalCost).Credit(AccountCodes.Cogs, totalCost);
            if (refund > 0) journal.Credit(AccountCodes.ForMode(req.RefundMode), refund);
            await p.JournalAsync(req.ShopId, today, "SalesReturn", note.Id, number, $"Credit note against {invoice.DocNumber}", journal);
            if (adjust > 0)
                Db.Allocations.Add(new Allocation
                {
                    ShopId = req.ShopId, FarmerId = invoice.FarmerId!.Value, SalesInvoiceId = invoice.Id, SalesReturnId = note.Id,
                    Kind = AllocationKind.SalesReturn, Amount = adjust, AllocationDate = today
                });
            return (note.Id, number);
        });
    }

    /// <summary>BR-09: a return or cancellation of a subsidised sale stays open until this is recorded.</summary>
    public async Task RecordPosTreatmentAsync(int shopId, int id, bool isReturn, string note)
    {
        p.User.Require(Perm.PosReconcile); p.User.RequireShop(shopId);
        Guard.That(!string.IsNullOrWhiteSpace(note), "Describe what was done on the PoS.");
        Privacy.RejectAadhaar(note);
        if (isReturn)
        {
            var r = await Db.SalesReturns.FirstOrDefaultAsync(x => x.Id == id && x.ShopId == shopId && x.PosTreatment == PosTreatment.Pending);
            Guard.That(r is not null, "Nothing is pending for this return.");
            r!.PosTreatment = PosTreatment.Recorded; r.PosNote = note.Trim();
        }
        else
        {
            var i = await Db.SalesInvoices.FirstOrDefaultAsync(x => x.Id == id && x.ShopId == shopId && x.CancelPosTreatment == PosTreatment.Pending);
            Guard.That(i is not null, "Nothing is pending for this bill.");
            i!.CancelPosTreatment = PosTreatment.Recorded; i.CancelPosNote = note.Trim();
        }
        await Db.SaveChangesAsync();
    }
}
