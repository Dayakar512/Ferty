using FertErp.Application;
using FertErp.Domain;
using Microsoft.EntityFrameworkCore;

namespace FertErp.Infrastructure.Services;

public record StockCheckInput(int ProductId, decimal PhysicalQuantity, decimal? PosQuantity, string? Explanation);
public record DayFigures(decimal OpeningCash, decimal ExpectedCash, decimal ExpectedUpi, decimal ExpectedCard);

public class MoneyService(PostingContext p)
{
    private FertDbContext Db => p.Db;

    /// <summary>Partial receipts, advances and bill-wise allocation (FR-27).</summary>
    public Task<PostResult> ReceiveAsync(ReceiptRequest req)
    {
        p.User.Require(Perm.Receipt);
        return p.PostOnceAsync(req.ShopId, req.IdempotencyKey, "Receipt", async () =>
        {
            var today = p.Today;
            await p.EnsureDayOpenAsync(req.ShopId, today);
            Guard.That(req.Amount > 0 && req.Amount == Rounding.Money(req.Amount), "Enter a valid amount.");
            Guard.That(Enum.IsDefined(req.Mode) && req.Mode != PaymentMode.Credit, "Choose how the money was received.");
            Privacy.RejectAadhaar(req.Reference, req.Notes);
            Guard.That(await p.Sql.LockFarmerAsync(Db, req.FarmerId), "Farmer not found.");
            var open = (await p.OpenItemsAsync(req.FarmerId)).Where(i => i.ShopId == req.ShopId).ToList();
            var chosen = req.Bills.Where(b => b.Amount != 0).ToList();
            var plan = new List<(int? Invoice, int? Opening, decimal Amount)>();
            if (chosen.Count > 0)
            {
                foreach (var b in chosen)
                {
                    var item = open.FirstOrDefault(i => i.SalesInvoiceId == b.SalesInvoiceId && i.OpeningDueId == b.OpeningDueId);
                    Guard.That(item is not null && b.Amount > 0 && b.Amount <= item.Open && b.Amount == Rounding.Money(b.Amount),
                        "An allocation is more than the amount due on that bill.");
                    plan.Add((b.SalesInvoiceId, b.OpeningDueId, b.Amount));
                }
                Guard.That(plan.Select(x => (x.Invoice, x.Opening)).Distinct().Count() == plan.Count && plan.Sum(x => x.Amount) <= req.Amount,
                    "Allocations are more than the amount received.");
            }
            else
                plan = CreditRules.AllocateOldestFirst(open.Select(i => (i, i.Due, i.Open)), req.Amount)
                    .Select(x => (x.Key.SalesInvoiceId, x.Key.OpeningDueId, x.Amount)).ToList();

            var number = await p.NextNumberAsync(req.ShopId, today, "RCT");
            var receipt = new Receipt
            {
                ShopId = req.ShopId, DocNumber = number, ReceiptDate = today, FarmerId = req.FarmerId, Mode = req.Mode,
                Amount = req.Amount, Reference = req.Reference, Notes = req.Notes, CreatedByUserId = p.User.UserId
            };
            Db.Receipts.Add(receipt);
            await Db.SaveChangesAsync();
            Db.Allocations.AddRange(plan.Select(x => new Allocation
            {
                ShopId = req.ShopId, FarmerId = req.FarmerId, SalesInvoiceId = x.Invoice, OpeningDueId = x.Opening,
                ReceiptId = receipt.Id, Kind = AllocationKind.Receipt, Amount = x.Amount, AllocationDate = today
            }));
            await p.JournalAsync(req.ShopId, today, "Receipt", receipt.Id, number, "Receipt from farmer",
                new JournalBuilder().Debit(AccountCodes.ForMode(req.Mode), req.Amount).Credit(AccountCodes.Receivable, req.Amount, req.FarmerId));
            return (receipt.Id, number);
        });
    }

    public Task<PostResult> PaySupplierAsync(int shopId, string key, int supplierId, PaymentMode mode, decimal amount, string? reference)
    {
        p.User.Require(Perm.Payments);
        return p.PostOnceAsync(shopId, key, "SupplierPayment", async () =>
        {
            var today = p.Today;
            await p.EnsureDayOpenAsync(shopId, today);
            Guard.That(amount > 0 && amount == Rounding.Money(amount) && mode is PaymentMode.Cash or PaymentMode.Bank or PaymentMode.Upi,
                "Enter a valid amount and payment mode.");
            Guard.That(await Db.Suppliers.AnyAsync(s => s.Id == supplierId), "Select a supplier.");
            var number = await p.NextNumberAsync(shopId, today, "SPY");
            var payment = new SupplierPayment
            {
                ShopId = shopId, DocNumber = number, PaymentDate = today, SupplierId = supplierId, Mode = mode, Amount = amount,
                Reference = reference, CreatedByUserId = p.User.UserId
            };
            Db.SupplierPayments.Add(payment);
            await Db.SaveChangesAsync();
            // UPI paid out leaves the bank account, not the UPI collection account.
            await p.JournalAsync(shopId, today, "SupplierPayment", payment.Id, number, "Supplier payment",
                new JournalBuilder().Debit(AccountCodes.Payable, amount, supplierId: supplierId)
                    .Credit(mode == PaymentMode.Cash ? AccountCodes.Cash : AccountCodes.Bank, amount));
            return (payment.Id, number);
        });
    }

    public Task<PostResult> ExpenseAsync(int shopId, string key, string head, PaymentMode mode, decimal amount, string narration)
    {
        p.User.Require(Perm.Payments);
        return p.PostOnceAsync(shopId, key, "Expense", async () =>
        {
            var today = p.Today;
            await p.EnsureDayOpenAsync(shopId, today);
            Guard.That(amount > 0 && amount == Rounding.Money(amount) && mode is PaymentMode.Cash or PaymentMode.Bank,
                "Enter a valid amount, paid by cash or bank.");
            Guard.That(!string.IsNullOrWhiteSpace(head), "Enter the expense head.");
            var number = await p.NextNumberAsync(shopId, today, "EXP");
            var expense = new Expense
            {
                ShopId = shopId, DocNumber = number, ExpenseDate = today, Head = head.Trim(), Mode = mode, Amount = amount,
                Narration = narration ?? "", CreatedByUserId = p.User.UserId
            };
            Db.Expenses.Add(expense);
            await Db.SaveChangesAsync();
            await p.JournalAsync(shopId, today, "Expense", expense.Id, number, $"{head}: {narration}",
                new JournalBuilder().Debit(AccountCodes.Expenses, amount).Credit(AccountCodes.ForMode(mode), amount));
            return (expense.Id, number);
        });
    }

    // ----- Day close (FR-32) -----
    public async Task<DayFigures> DayFiguresAsync(int shopId, DateOnly date)
    {
        p.User.RequireShop(shopId);
        var accounts = await Db.Accounts.AsNoTracking().ToDictionaryAsync(a => a.Code, a => a.Id);
        var entries = await Db.JournalEntries.AsNoTracking().Include(e => e.Lines)
            .Where(e => e.ShopId == shopId && e.EntryDate == date).ToListAsync();
        decimal Movement(string code) => entries.SelectMany(e => e.Lines).Where(l => l.AccountId == accounts[code]).Sum(l => l.Debit - l.Credit);
        var cashId = accounts[AccountCodes.Cash];
        var earlierIds = Db.JournalEntries.Where(e => e.ShopId == shopId && e.EntryDate < date).Select(e => e.Id);
        var opening = await Db.JournalLines.Where(l => l.AccountId == cashId && earlierIds.Contains(l.JournalEntryId)).SumAsync(l => l.Debit - l.Credit);
        return new DayFigures(opening, opening + Movement(AccountCodes.Cash), Movement(AccountCodes.Upi), Movement(AccountCodes.Card));
    }

    public static decimal CountCash(IReadOnlyDictionary<int, int> denominations)
    {
        Guard.That(denominations.All(d => d.Key > 0 && d.Value >= 0), "Denomination counts cannot be negative.");
        return denominations.Sum(d => (decimal)d.Key * d.Value);
    }

    public Task<PostResult> SubmitDayCloseAsync(int shopId, string key, DateOnly date, IReadOnlyDictionary<int, int> denominations,
        decimal actualUpi, decimal actualCard, string? differenceReason, List<StockCheckInput> stock)
    {
        p.User.Require(Perm.DayCloseSubmit);
        return p.PostOnceAsync(shopId, key, "DayClose", async () =>
        {
            Guard.That(date <= p.Today, "A future day cannot be closed.");
            await p.EnsureDayOpenAsync(shopId, date);
            var figures = await DayFiguresAsync(shopId, date);
            var counted = CountCash(denominations);
            var differs = counted != figures.ExpectedCash || actualUpi != figures.ExpectedUpi || actualCard != figures.ExpectedCard;
            Guard.That(!differs || !string.IsNullOrWhiteSpace(differenceReason),
                $"Totals differ (cash expected {figures.ExpectedCash:N2}, counted {counted:N2}). Enter the reason.");
            foreach (var check in stock)
            {
                // Book stock is the position now, so count stock on the day being closed.
                var book = await Db.StockBalances.AsNoTracking().Where(s => s.ShopId == shopId && s.ProductId == check.ProductId).SumAsync(s => s.Quantity);
                var mismatch = check.PhysicalQuantity != book || (check.PosQuantity is not null && check.PosQuantity != book);
                Guard.That(!mismatch || !string.IsNullOrWhiteSpace(check.Explanation), "Explain every stock difference.");
                Db.StockReconciliations.Add(new StockReconciliation
                {
                    ShopId = shopId, BusinessDate = date, ProductId = check.ProductId, BookQuantity = book,
                    PhysicalQuantity = check.PhysicalQuantity, PosQuantity = check.PosQuantity, Explanation = check.Explanation
                });
            }
            var close = new DayClose
            {
                ShopId = shopId, BusinessDate = date, Denominations = string.Join(", ", denominations.Where(d => d.Value > 0).Select(d => $"{d.Key}x{d.Value}")),
                OpeningCash = figures.OpeningCash, ExpectedCash = figures.ExpectedCash, CountedCash = counted,
                ExpectedUpi = figures.ExpectedUpi, ActualUpi = actualUpi, ExpectedCard = figures.ExpectedCard, ActualCard = actualCard,
                DifferenceReason = differenceReason, SubmittedByUserId = p.User.UserId, SubmittedAtUtc = p.Now
            };
            Db.DayCloses.Add(close);
            await Db.SaveChangesAsync();
            return (close.Id, $"DAY-{date:yyyyMMdd}");
        });
    }

    public Task<PostResult> DecideDayCloseAsync(int shopId, int id, bool approve)
    {
        p.User.Require(Perm.DayCloseApprove);
        return p.PostOnceAsync(shopId, $"dayclose-{id}", "DayCloseDecision", async () =>
        {
            var close = await Db.DayCloses.FirstOrDefaultAsync(d => d.Id == id && d.ShopId == shopId);
            Guard.That(close is { Status: DayCloseStatus.Submitted }, "This day close was already decided.");
            Guard.That(close!.SubmittedByUserId != p.User.UserId || p.User.Role == UserRole.Owner, "Another manager must approve your day close.");
            close.Status = approve ? DayCloseStatus.Locked : DayCloseStatus.Rejected;
            close.ApprovedByUserId = p.User.UserId; close.ApprovedAtUtc = p.Now;
            var no = $"DAY-{close.BusinessDate:yyyyMMdd}";
            var difference = close.CountedCash - close.ExpectedCash;
            if (approve && difference != 0)
                await p.JournalAsync(shopId, close.BusinessDate, "DayClose", close.Id, no, $"Cash difference: {close.DifferenceReason}",
                    new JournalBuilder().Debit(AccountCodes.Cash, difference).Credit(AccountCodes.Expenses, difference));
            return (close.Id, no);
        });
    }
}
