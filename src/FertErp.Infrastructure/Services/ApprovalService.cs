using System.Text.Json;
using FertErp.Application;
using FertErp.Domain;
using Microsoft.EntityFrameworkCore;

namespace FertErp.Infrastructure.Services;

/// <summary>One queue for cancellations, discounts and credit overrides (FR-36). Stock adjustments are approved in StockService.</summary>
public class ApprovalService(PostingContext p, SalesService sales)
{
    private FertDbContext Db => p.Db;

    public async Task<int> RequestForHeldBillAsync(int shopId, int heldBillId, ApprovalType type, string reason)
    {
        p.User.Require(Perm.Sale); p.User.RequireShop(shopId);
        Guard.That(type is ApprovalType.Discount or ApprovalType.CreditOverride && !string.IsNullOrWhiteSpace(reason), "Choose the approval type and give a reason.");
        var held = await Db.HeldBills.AsNoTracking().FirstOrDefaultAsync(h => h.Id == heldBillId && h.ShopId == shopId);
        Guard.That(held is not null, "Held bill not found.");
        var bill = JsonSerializer.Deserialize<SaleRequest>(held!.PayloadJson)!;
        var credit = bill.Payments.Where(x => x.Mode == PaymentMode.Credit).Sum(x => x.Amount);
        var request = new ApprovalRequest
        {
            ShopId = shopId, Type = type, ReferenceId = heldBillId, PayloadHash = bill.ApprovalHash(), Reason = reason.Trim(),
            Summary = $"{held.Label}: {bill.Lines.Count} lines, discount {bill.Lines.Sum(l => l.Discount):N2}, credit {credit:N2}",
            RequestedByUserId = p.User.UserId, RequestedAtUtc = p.Now
        };
        Db.ApprovalRequests.Add(request);
        await Db.SaveChangesAsync();
        return request.Id;
    }

    public async Task DecideAsync(int shopId, int id, bool approve, string? note)
    {
        p.User.Require(Perm.Approve); p.User.RequireShop(shopId);
        // Read without tracking: the posting transaction must see the latest status after it takes the lock.
        var request = await Db.ApprovalRequests.AsNoTracking().FirstOrDefaultAsync(a => a.Id == id && a.ShopId == shopId);
        Guard.That(request is { Status: WorkflowStatus.Pending }, "This request was already decided.");
        Guard.That(!approve || request!.Type != ApprovalType.CreditOverride || p.User.Has(Perm.CreditOverride), "Only the owner can approve a credit override.");
        Guard.That(request!.RequestedByUserId != p.User.UserId || p.User.Role == UserRole.Owner, "Another person must approve your request.");
        if (approve && request.Type == ApprovalType.SaleCancellation)
        {
            await sales.CancelApprovedAsync(shopId, id, note);
            return;
        }
        await p.PostOnceAsync(shopId, $"approval-{id}", "Approval", async () =>
        {
            var current = await Db.ApprovalRequests.FirstAsync(a => a.Id == id && a.ShopId == shopId);
            Guard.That(current.Status == WorkflowStatus.Pending, "This request was already decided.");
            current.Status = approve ? WorkflowStatus.Approved : WorkflowStatus.Rejected;
            current.DecidedByUserId = p.User.UserId; current.DecidedAtUtc = p.Now; current.DecisionNote = note;
            return (id, $"APR-{id}");
        });
    }
}
