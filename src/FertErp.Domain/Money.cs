namespace FertErp.Domain;

public class Receipt : ShopEntity
{
    [Len(40)] public string DocNumber { get; set; } = "";
    public DateOnly ReceiptDate { get; set; }
    public int FarmerId { get; set; }
    public PaymentMode Mode { get; set; }
    public decimal Amount { get; set; }
    [Len(60)] public string? Reference { get; set; }
    [Len(500)] public string? Notes { get; set; }
    public int CreatedByUserId { get; set; }
}
/// <summary>A farmer due brought over from the old books.</summary>
public class OpeningDue : ShopEntity
{
    public int FarmerId { get; set; }
    public decimal Amount { get; set; }
    public DateOnly AsOfDate { get; set; }
    public DateOnly DueDate { get; set; }
    public Season Season { get; set; }
    public int SeasonYear { get; set; }
}
/// <summary>Append-only bill-wise settlement. A reversal is a new negative row.</summary>
public class Allocation : ShopEntity
{
    public int FarmerId { get; set; }
    public int? SalesInvoiceId { get; set; }
    public int? OpeningDueId { get; set; }
    public int? ReceiptId { get; set; }
    public int? SalesReturnId { get; set; }
    public AllocationKind Kind { get; set; }
    public decimal Amount { get; set; }
    public DateOnly AllocationDate { get; set; }
}
public class SupplierPayment : ShopEntity
{
    [Len(40)] public string DocNumber { get; set; } = "";
    public DateOnly PaymentDate { get; set; }
    public int SupplierId { get; set; }
    public PaymentMode Mode { get; set; }
    public decimal Amount { get; set; }
    [Len(60)] public string? Reference { get; set; }
    public int CreatedByUserId { get; set; }
}
public class Expense : ShopEntity
{
    [Len(40)] public string DocNumber { get; set; } = "";
    public DateOnly ExpenseDate { get; set; }
    [Len(60)] public string Head { get; set; } = "";
    public PaymentMode Mode { get; set; }
    public decimal Amount { get; set; }
    [Len(500)] public string Narration { get; set; } = "";
    public int CreatedByUserId { get; set; }
}
public class Account : Entity
{
    [Len(10)] public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public AccountType Type { get; set; }
}
/// <summary>Append-only. Every entry balances.</summary>
public class JournalEntry : ShopEntity
{
    public DateOnly EntryDate { get; set; }
    [Len(30)] public string DocumentType { get; set; } = "";
    public int DocumentId { get; set; }
    [Len(40)] public string DocumentNo { get; set; } = "";
    [Len(500)] public string Narration { get; set; } = "";
    public int CreatedByUserId { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public List<JournalLine> Lines { get; set; } = new();
}
public class JournalLine : Entity
{
    public int JournalEntryId { get; set; }
    public int AccountId { get; set; }
    public decimal Debit { get; set; }
    public decimal Credit { get; set; }
    public int? FarmerId { get; set; }
    public int? SupplierId { get; set; }
}
public class DayClose : ShopEntity
{
    public DateOnly BusinessDate { get; set; }
    [Len(500)] public string Denominations { get; set; } = "";
    public decimal OpeningCash { get; set; }
    public decimal ExpectedCash { get; set; }
    public decimal CountedCash { get; set; }
    public decimal ExpectedUpi { get; set; }
    public decimal ActualUpi { get; set; }
    public decimal ExpectedCard { get; set; }
    public decimal ActualCard { get; set; }
    [Len(500)] public string? DifferenceReason { get; set; }
    public DayCloseStatus Status { get; set; } = DayCloseStatus.Submitted;
    public int SubmittedByUserId { get; set; }
    public DateTime SubmittedAtUtc { get; set; }
    public int? ApprovedByUserId { get; set; }
    public DateTime? ApprovedAtUtc { get; set; }
}
/// <summary>PoS, book and physical stock captured at day close.</summary>
public class StockReconciliation : ShopEntity
{
    public DateOnly BusinessDate { get; set; }
    public int ProductId { get; set; }
    [Quantity] public decimal BookQuantity { get; set; }
    [Quantity] public decimal PhysicalQuantity { get; set; }
    [Quantity] public decimal? PosQuantity { get; set; }
    [Len(500)] public string? Explanation { get; set; }
}
