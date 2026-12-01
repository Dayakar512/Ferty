using FertErp.Application;
using FertErp.Domain;
using Microsoft.EntityFrameworkCore;

namespace FertErp.Infrastructure.Services;

public class StockService(PostingContext p)
{
    private FertDbContext Db => p.Db;

    /// <summary>quantity: a signed change, or the counted quantity when the reason is CountDifference.</summary>
    public async Task<int> CreateAdjustmentAsync(int shopId, int godownId, int batchId, AdjustmentReason reason, decimal quantity,
        string notes, int? targetBatchId = null, decimal targetQuantity = 0)
    {
        p.User.Require(Perm.StockAdjust); p.User.RequireShop(shopId);
        Guard.That(Enum.IsDefined(reason) && !string.IsNullOrWhiteSpace(notes), "Choose a reason and add notes.");
        Guard.That(Rounding.Qty(quantity) == quantity, "Use at most 3 decimal places.");
        Guard.That(await Db.Godowns.AnyAsync(g => g.Id == godownId && g.ShopId == shopId), "Select a godown of this shop.");
        var batch = await Db.Batches.AsNoTracking().FirstOrDefaultAsync(b => b.Id == batchId);
        Guard.That(batch is not null, "Batch not found.");
        var change = quantity;
        if (reason == AdjustmentReason.CountDifference)
        {
            Guard.That(quantity >= 0, "A counted quantity cannot be negative.");
            var book = await Db.StockBalances.AsNoTracking().Where(s => s.ShopId == shopId && s.GodownId == godownId && s.BatchId == batchId)
                .SumAsync(s => s.Quantity);
            change = quantity - book;
            Guard.That(change != 0, "The count matches book stock; no adjustment is needed.");
        }
        else Guard.That(change < 0, "Enter a negative quantity for damage, weight loss, write-off or repacking.");
        if (reason == AdjustmentReason.Repack)
        {
            var source = await Db.Products.AsNoTracking().FirstAsync(x => x.Id == batch!.ProductId);
            Guard.That(source.AllowRepack, $"Repacking is not permitted for {source.Name}.");
            var target = await Db.Batches.AsNoTracking().FirstOrDefaultAsync(b => b.Id == targetBatchId);
            Guard.That(target is not null && target.Id != batchId && targetQuantity > 0, "Choose the target batch and quantity.");
            // A repack must not extend the shelf life of the goods.
            Guard.That(batch!.ExpiryDate is null || target!.ExpiryDate <= batch.ExpiryDate, "The target batch cannot expire later than the source batch.");
        }
        var adjustment = new StockAdjustment
        {
            ShopId = shopId, GodownId = godownId, BatchId = batchId, Reason = reason, QuantityChange = change,
            TargetBatchId = reason == AdjustmentReason.Repack ? targetBatchId : null,
            TargetQuantity = reason == AdjustmentReason.Repack ? targetQuantity : 0,
            Notes = notes.Trim(), CreatedByUserId = p.User.UserId, CreatedAtUtc = p.Now
        };
        Db.StockAdjustments.Add(adjustment);
        await Db.SaveChangesAsync();
        return adjustment.Id;
    }

    public Task<PostResult> DecideAdjustmentAsync(int shopId, int id, bool approve)
    {
        p.User.Require(Perm.StockApprove);
        return p.PostOnceAsync(shopId, $"adjust-{id}", "Adjustment", async () =>
        {
            var a = await Db.StockAdjustments.FirstOrDefaultAsync(x => x.Id == id && x.ShopId == shopId);
            Guard.That(a is { Status: WorkflowStatus.Pending }, "This adjustment was already decided.");
            if (a!.CreatedByUserId == p.User.UserId)
            {
                // BR-08: self-approval only for an owner who is the only active user of the shop.
                var userIds = await Db.UserShops.Where(u => u.ShopId == shopId).Select(u => u.UserId).ToListAsync();
                var others = await Db.Users.CountAsync(u => userIds.Contains(u.Id) && u.IsActive && u.Id != p.User.UserId);
                Guard.That(p.User.Role == UserRole.Owner && others == 0, "You cannot approve your own stock adjustment.");
                Db.AuditLogs.Add(new AuditLog
                {
                    ShopId = shopId, UserId = p.User.UserId, UserName = p.User.UserName, AtUtc = p.Now,
                    Action = "SelfApproval", EntityName = nameof(StockAdjustment), EntityId = id.ToString()
                });
            }
            a.Status = approve ? WorkflowStatus.Approved : WorkflowStatus.Rejected;
            a.DecidedByUserId = p.User.UserId;
            a.DecidedAtUtc = p.Now;
            var no = $"ADJ-{a.Id}";
            if (!approve) return (a.Id, no);

            var today = p.Today;
            await p.EnsureDayOpenAsync(shopId, today);
            var batch = await Db.Batches.AsNoTracking().FirstAsync(b => b.Id == a.BatchId);
            var cost = await p.UnitCostAsync(shopId, a.BatchId);
            var type = a.Reason == AdjustmentReason.Repack ? MovementType.Repack : MovementType.Adjustment;
            await p.MoveStockAsync(shopId, a.GodownId, batch.ProductId, batch.Id, a.QuantityChange, cost, type, today, "Adjustment", a.Id, no);
            var value = Rounding.Money(a.QuantityChange * cost);
            if (a.Reason == AdjustmentReason.Repack)
            {
                var target = await Db.Batches.AsNoTracking().FirstAsync(b => b.Id == a.TargetBatchId);
                await p.MoveStockAsync(shopId, a.GodownId, target.ProductId, target.Id, a.TargetQuantity,
                    Rounding.Qty(-value / a.TargetQuantity), MovementType.Repack, today, "Adjustment", a.Id, no);
            }
            else
                await p.JournalAsync(shopId, today, "Adjustment", a.Id, no, $"{a.Reason}: {a.Notes}",
                    new JournalBuilder().Debit(AccountCodes.Inventory, value).Credit(AccountCodes.StockLoss, value));
            return (a.Id, no);
        });
    }

    /// <summary>Moves every expired balance into the quarantine godown (FR-14).</summary>
    public Task<PostResult> QuarantineExpiredAsync(int shopId, string key)
    {
        p.User.Require(Perm.BatchHold);
        return p.PostOnceAsync(shopId, key, "Quarantine", async () =>
        {
            var today = p.Today;
            await p.EnsureDayOpenAsync(shopId, today);
            var quarantine = await Db.Godowns.FirstOrDefaultAsync(g => g.ShopId == shopId && g.IsQuarantine && g.IsActive);
            Guard.That(quarantine is not null, "Create a quarantine godown first.");
            var expired = await Db.Batches.Where(b => b.ExpiryDate != null && b.ExpiryDate < today).Select(b => b.Id).ToListAsync();
            var balances = await Db.StockBalances.AsNoTracking()
                .Where(s => s.ShopId == shopId && s.GodownId != quarantine!.Id && s.Quantity > 0 && expired.Contains(s.BatchId)).ToListAsync();
            var no = $"QTN-{today:yyMMdd}";
            foreach (var s in balances)
            {
                var quantity = s.Quantity;
                var cost = await p.UnitCostAsync(shopId, s.BatchId);
                await p.MoveStockAsync(shopId, s.GodownId, s.ProductId, s.BatchId, -quantity, cost, MovementType.Adjustment, today, "Quarantine", quarantine!.Id, no);
                await p.MoveStockAsync(shopId, quarantine.Id, s.ProductId, s.BatchId, quantity, cost, MovementType.Adjustment, today, "Quarantine", quarantine.Id, no);
            }
            return (quarantine!.Id, $"{balances.Count} balances moved");
        });
    }

    public async Task PlaceHoldAsync(int shopId, int batchId, HoldType type, string reason)
    {
        p.User.Require(Perm.BatchHold); p.User.RequireShop(shopId);
        Guard.That(Enum.IsDefined(type) && !string.IsNullOrWhiteSpace(reason), "Choose a hold type and give a reason.");
        Guard.That(await Db.Batches.AnyAsync(b => b.Id == batchId), "Batch not found.");
        Db.BatchHolds.Add(new BatchHold { ShopId = shopId, BatchId = batchId, Type = type, Reason = reason.Trim(), PlacedByUserId = p.User.UserId, PlacedAtUtc = p.Now });
        await Db.SaveChangesAsync();
    }

    public async Task ReleaseHoldAsync(int shopId, int holdId, string note)
    {
        p.User.Require(Perm.BatchHold); p.User.RequireShop(shopId);
        var hold = await Db.BatchHolds.FirstOrDefaultAsync(h => h.Id == holdId && h.ShopId == shopId && h.ReleasedAtUtc == null);
        Guard.That(hold is not null && !string.IsNullOrWhiteSpace(note), "Give a note to release this hold.");
        hold!.ReleasedAtUtc = p.Now; hold.ReleasedByUserId = p.User.UserId; hold.ReleaseNote = note.Trim();
        await Db.SaveChangesAsync();
    }

    /// <summary>Sellable stock of a product in first-expiry-first-out order.</summary>
    public async Task<List<BatchStock>> SellableAsync(int shopId, int productId)
    {
        p.User.RequireShop(shopId);
        var today = p.Today;
        var godowns = await Db.Godowns.Where(g => g.ShopId == shopId && g.IsActive && !g.IsQuarantine).Select(g => g.Id).ToListAsync();
        var balances = await Db.StockBalances.AsNoTracking()
            .Where(s => s.ShopId == shopId && s.ProductId == productId && s.Quantity > 0 && godowns.Contains(s.GodownId)).ToListAsync();
        var ids = balances.Select(b => b.BatchId).ToList();
        var batches = await Db.Batches.AsNoTracking().Where(b => ids.Contains(b.Id)).ToDictionaryAsync(b => b.Id);
        var held = await Db.BatchHolds.Where(h => ids.Contains(h.BatchId) && h.ReleasedAtUtc == null).Select(h => h.BatchId).ToListAsync();
        return balances.Where(b => !held.Contains(b.BatchId) && !BatchRules.IsExpired(batches[b.BatchId].ExpiryDate, today))
            .Select(b => new BatchStock(b.BatchId, b.GodownId, batches[b.BatchId].BatchNo, batches[b.BatchId].ExpiryDate, b.Quantity))
            .OrderBy(b => b.ExpiryDate ?? DateOnly.MaxValue).ThenBy(b => b.BatchId).ToList();
    }
}
