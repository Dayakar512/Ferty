using System.Data;
using FertErp.Application;
using FertErp.Domain;
using Microsoft.EntityFrameworkCore;

namespace FertErp.Infrastructure.Services;

/// <summary>Shared posting steps. Bill, stock, ledger and accounting entries commit in one transaction.</summary>
public class PostingContext(FertDbContext db, IDbPrimitives sql, ICurrentUser user, IClock clock)
{
    public FertDbContext Db => db;
    public IDbPrimitives Sql => sql;
    public ICurrentUser User => user;
    public DateTime Now => clock.UtcNow;
    public DateOnly Today => IndiaTime.Today(clock.UtcNow);

    public async Task<PostResult> PostOnceAsync(int shopId, string key, string documentType,
        Func<Task<(int Id, string No)>> work)
    {
        user.RequireShop(shopId);
        Guard.That(!string.IsNullOrWhiteSpace(key) && key.Length <= 80, "The request key is missing. Reload the page.");
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        Guard.That(await sql.LockShopAsync(db, shopId), "Shop not found.");
        var done = await db.PostedRequests.AsNoTracking().FirstOrDefaultAsync(p => p.Key == key);
        if (done is not null)
        {
            Guard.That(done.ShopId == shopId && done.UserId == user.UserId && done.DocumentType == documentType,
                "This request key was already used. Reload the page.");
            return new PostResult(done.DocumentId, done.DocumentNo, true);
        }
        var (id, no) = await work();
        db.PostedRequests.Add(new PostedRequest
        {
            Key = key, ShopId = shopId, UserId = user.UserId, DocumentType = documentType,
            DocumentId = id, DocumentNo = no, AtUtc = Now
        });
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return new PostResult(id, no, false);
    }

    public async Task EnsureDayOpenAsync(int shopId, DateOnly date) =>
        Guard.That(!await db.DayCloses.AnyAsync(d => d.ShopId == shopId && d.BusinessDate == date && d.Status != DayCloseStatus.Rejected),
            $"{date:dd-MM-yyyy} is closed or awaiting closing approval.");

    public async Task<FinancialYear> FinancialYearAsync(DateOnly date)
    {
        var year = await db.FinancialYears.FirstOrDefaultAsync(f => f.StartDate <= date && f.EndDate >= date);
        Guard.That(year is not null && !year.IsClosed, $"No open financial year covers {date:dd-MM-yyyy}.");
        return year!;
    }

    /// <summary>BR-07: sequential per shop, series and financial year. A rollback returns the number.</summary>
    public async Task<string> NextNumberAsync(int shopId, DateOnly date, string docType)
    {
        var year = await FinancialYearAsync(date);
        var series = await db.NumberSeries.AsNoTracking()
            .FirstOrDefaultAsync(s => s.ShopId == shopId && s.FinancialYearId == year.Id && s.DocType == docType);
        if (series is null)
        {
            var shop = await db.Shops.AsNoTracking().FirstAsync(s => s.Id == shopId);
            series = new Domain.NumberSeries
            {
                ShopId = shopId, FinancialYearId = year.Id, DocType = docType,
                Prefix = shop.Code[..Math.Min(3, shop.Code.Length)] + docType[..1]
            };
            db.NumberSeries.Add(series);
            await db.SaveChangesAsync();
        }
        var number = await sql.TakeNumberAsync(db, series.Id);
        // GST limits an invoice number to 16 characters.
        var text = $"{series.Prefix}/{year.StartDate.Year % 100:00}-{year.EndDate.Year % 100:00}/{number:00000}";
        Guard.That(text.Length <= 16, "The number series prefix is too long. Keep it to 4 characters.");
        return text;
    }

    public async Task JournalAsync(int shopId, DateOnly date, string docType, int docId, string docNo, string narration, JournalBuilder builder)
    {
        var postings = builder.Build();
        if (postings.Count == 0) return;
        var accounts = await db.Accounts.AsNoTracking().ToDictionaryAsync(a => a.Code, a => a.Id);
        db.JournalEntries.Add(new JournalEntry
        {
            ShopId = shopId, EntryDate = date, DocumentType = docType, DocumentId = docId, DocumentNo = docNo,
            Narration = narration, CreatedByUserId = user.UserId, CreatedAtUtc = Now,
            Lines = postings.Select(p => new JournalLine
            {
                AccountId = accounts[p.Account], Debit = p.Debit, Credit = p.Credit, FarmerId = p.FarmerId, SupplierId = p.SupplierId
            }).ToList()
        });
    }

    /// <summary>Moves stock and writes the ledger row. Positive adds; negative removes and never goes below zero (BR-01).</summary>
    public async Task MoveStockAsync(int shopId, int godownId, int productId, int batchId, decimal change, decimal unitCost,
        MovementType type, DateOnly date, string docType, int docId, string docNo)
    {
        if (change == 0) return;
        if (change > 0) await sql.AddStockAsync(db, shopId, godownId, productId, batchId, change);
        else if (!await sql.TryRemoveStockAsync(db, shopId, godownId, batchId, -change))
        {
            var batchNo = await db.Batches.Where(b => b.Id == batchId).Select(b => b.BatchNo).FirstOrDefaultAsync();
            throw new RuleException($"Not enough stock in batch {batchNo}. Stock cannot go below zero.");
        }
        db.StockLedger.Add(new Domain.StockLedger
        {
            ShopId = shopId, GodownId = godownId, ProductId = productId, BatchId = batchId, DocDate = date, AtUtc = Now,
            Type = type, QuantityIn = change > 0 ? change : 0, QuantityOut = change < 0 ? -change : 0, UnitCost = unitCost,
            DocumentType = docType, DocumentId = docId, DocumentNo = docNo, UserId = user.UserId
        });
    }

    /// <summary>Weighted average landed cost of everything received into this batch at this shop.</summary>
    public async Task<decimal> UnitCostAsync(int shopId, int batchId)
    {
        var inward = await db.StockLedger.AsNoTracking()
            .Where(l => l.ShopId == shopId && l.BatchId == batchId && l.QuantityIn > 0 &&
                        (l.Type == MovementType.Opening || l.Type == MovementType.Purchase || l.Type == MovementType.Repack))
            .Select(l => new { l.QuantityIn, l.UnitCost }).ToListAsync();
        var quantity = inward.Sum(i => i.QuantityIn);
        return quantity == 0 ? 0 : Rounding.Qty(inward.Sum(i => i.QuantityIn * i.UnitCost) / quantity);
    }

    // ----- Farmer dues -----
    public record OpenItem(int? SalesInvoiceId, int? OpeningDueId, int ShopId, string Reference, DateOnly Date, DateOnly Due, decimal Open);

    public async Task<List<OpenItem>> OpenItemsAsync(int farmerId)
    {
        var bills = await db.SalesInvoices.AsNoTracking()
            .Where(i => i.FarmerId == farmerId && i.Status == DocStatus.Posted && i.CreditAmount > 0).ToListAsync();
        var dues = await db.OpeningDues.AsNoTracking().Where(d => d.FarmerId == farmerId).ToListAsync();
        var allocations = await db.Allocations.AsNoTracking().Where(a => a.FarmerId == farmerId).ToListAsync();
        return bills.Select(b => new OpenItem(b.Id, null, b.ShopId, b.DocNumber, b.InvoiceDate, b.DueDate ?? b.InvoiceDate,
                    b.CreditAmount - allocations.Where(a => a.SalesInvoiceId == b.Id).Sum(a => a.Amount)))
            .Concat(dues.Select(d => new OpenItem(null, d.Id, d.ShopId, "Opening due", d.AsOfDate, d.DueDate,
                    d.Amount - allocations.Where(a => a.OpeningDueId == d.Id).Sum(a => a.Amount))))
            .Where(i => i.Open > 0).OrderBy(i => i.Due).ThenBy(i => i.Date).ToList();
    }

    /// <summary>Net receivable across all shops. Negative means the farmer has paid in advance.</summary>
    public async Task<decimal> FarmerBalanceAsync(int farmerId)
    {
        var receivable = await db.Accounts.Where(a => a.Code == AccountCodes.Receivable).Select(a => a.Id).FirstAsync();
        return await db.JournalLines.Where(l => l.AccountId == receivable && l.FarmerId == farmerId)
            .SumAsync(l => l.Debit - l.Credit);
    }
}
