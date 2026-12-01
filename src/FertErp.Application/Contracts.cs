using System.Security.Cryptography;
using System.Text;
using FertErp.Domain;
namespace FertErp.Application;

public class SaleLineInput
{
    public int ProductId { get; set; }
    public int BatchId { get; set; }
    public int GodownId { get; set; }
    public string UnitName { get; set; } = "";
    public decimal Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal Discount { get; set; }
}
public class PaymentInput
{
    public PaymentMode Mode { get; set; }
    public decimal Amount { get; set; }
    public string? Reference { get; set; }
}
public class SaleRequest
{
    public int ShopId { get; set; }
    public string IdempotencyKey { get; set; } = "";
    public DateOnly? InvoiceDate { get; set; }
    public int? FarmerId { get; set; }
    public string BuyerName { get; set; } = "";
    public string? BuyerMobile { get; set; }
    public List<SaleLineInput> Lines { get; set; } = new();
    public List<PaymentInput> Payments { get; set; } = new();
    public string? PosReference { get; set; }
    public DateOnly? PosTransactionDate { get; set; }
    public string? BookingRef { get; set; }
    public DateOnly? DueDate { get; set; }
    public string? OverrideReason { get; set; }
    public int? ApprovalId { get; set; }
    public int? HeldBillId { get; set; }

    /// <summary>Binds an approval to exactly this shop, farmer, lines and credit amount.</summary>
    public string ApprovalHash()
    {
        var text = new StringBuilder().Append(ShopId).Append('|').Append(FarmerId).Append('|');
        foreach (var l in Lines.OrderBy(l => l.ProductId).ThenBy(l => l.BatchId).ThenBy(l => l.GodownId).ThenBy(l => l.Quantity))
            text.Append(FormattableString.Invariant($"{l.ProductId},{l.BatchId},{l.GodownId},{l.UnitName},{l.Quantity:0.###},{l.UnitPrice:0.00},{l.Discount:0.00};"));
        text.Append(FormattableString.Invariant($"|{Payments.Where(p => p.Mode == PaymentMode.Credit).Sum(p => p.Amount):0.00}"));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
    }
}
public record PostResult(int DocumentId, string DocumentNo, bool AlreadyPosted);

public class PurchaseLineInput
{
    public int ProductId { get; set; }
    public string BatchNo { get; set; } = "";
    public DateOnly? MfgDate { get; set; }
    public DateOnly? ExpiryDate { get; set; }
    public decimal? BatchMrp { get; set; }
    public decimal Quantity { get; set; }
    public decimal FreeQuantity { get; set; }
    public decimal Rate { get; set; }
}
public class PurchaseRequest
{
    public int ShopId { get; set; }
    public string IdempotencyKey { get; set; } = "";
    public int GodownId { get; set; }
    public int SupplierId { get; set; }
    public string SupplierInvoiceNo { get; set; } = "";
    public DateOnly InvoiceDate { get; set; }
    public decimal Freight { get; set; }
    public decimal Loading { get; set; }
    public decimal Unloading { get; set; }
    public bool ChargesPaidInCash { get; set; }
    public decimal RoundOff { get; set; }
    public List<PurchaseLineInput> Lines { get; set; } = new();
}
public class ReturnLineInput
{
    public int SourceLineId { get; set; }
    public decimal BaseQuantity { get; set; }
    public ReturnCondition Condition { get; set; } = ReturnCondition.Saleable;
}
public class SalesReturnRequest
{
    public int ShopId { get; set; }
    public string IdempotencyKey { get; set; } = "";
    public int SalesInvoiceId { get; set; }
    public string Reason { get; set; } = "";
    public PaymentMode RefundMode { get; set; } = PaymentMode.Cash;
    public List<ReturnLineInput> Lines { get; set; } = new();
}
public class PurchaseReturnRequest
{
    public int ShopId { get; set; }
    public string IdempotencyKey { get; set; } = "";
    public int PurchaseInvoiceId { get; set; }
    public int GodownId { get; set; }
    public string Reason { get; set; } = "";
    public List<ReturnLineInput> Lines { get; set; } = new();
}
public class ReceiptRequest
{
    public int ShopId { get; set; }
    public string IdempotencyKey { get; set; } = "";
    public int FarmerId { get; set; }
    public PaymentMode Mode { get; set; } = PaymentMode.Cash;
    public decimal Amount { get; set; }
    public string? Reference { get; set; }
    public string? Notes { get; set; }
    /// <summary>Bill-wise choice. When empty the oldest due is settled first; any excess stays as an advance.</summary>
    public List<BillAllocation> Bills { get; set; } = new();
}
public class BillAllocation
{
    public int? SalesInvoiceId { get; set; }
    public int? OpeningDueId { get; set; }
    public decimal Amount { get; set; }
}

public record ReportTable(string Title, List<string> Columns, List<object?[]> Rows, string? Note = null);
public record ReportFilter(int ShopId, DateOnly From, DateOnly To, int? ProductId = null, int? FarmerId = null, int? SupplierId = null, string? Search = null);
