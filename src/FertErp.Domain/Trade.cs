namespace FertErp.Domain;

public class PurchaseInvoice : ShopEntity
{
    public int GodownId { get; set; }
    public int SupplierId { get; set; }
    [Len(40)] public string DocNumber { get; set; } = "";
    [Len(60)] public string SupplierInvoiceNo { get; set; } = "";
    public DateOnly InvoiceDate { get; set; }
    public DateOnly PostingDate { get; set; }
    public decimal TaxableAmount { get; set; }
    public decimal Cgst { get; set; }
    public decimal Sgst { get; set; }
    public decimal Igst { get; set; }
    public decimal Freight { get; set; }
    public decimal Loading { get; set; }
    public decimal Unloading { get; set; }
    public bool ChargesPaidInCash { get; set; }
    public decimal RoundOff { get; set; }
    /// <summary>Amount payable to the supplier.</summary>
    public decimal TotalAmount { get; set; }
    public int CreatedByUserId { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public List<PurchaseInvoiceLine> Lines { get; set; } = new();
}
public class PurchaseInvoiceLine : Entity
{
    public int PurchaseInvoiceId { get; set; }
    public int ProductId { get; set; }
    public int BatchId { get; set; }
    [Quantity] public decimal Quantity { get; set; }
    [Quantity] public decimal FreeQuantity { get; set; }
    public decimal Rate { get; set; }
    [Len(10)] public string HsnCode { get; set; } = "";
    public decimal TaxRatePercent { get; set; }
    public decimal TaxableAmount { get; set; }
    public decimal TaxAmount { get; set; }
    public decimal LandedCharges { get; set; }
    [Quantity] public decimal LandedUnitCost { get; set; }
}
public class PurchaseReturn : ShopEntity
{
    public int PurchaseInvoiceId { get; set; }
    public int SupplierId { get; set; }
    [Len(40)] public string DocNumber { get; set; } = "";
    public DateOnly ReturnDate { get; set; }
    [Len(500)] public string Reason { get; set; } = "";
    public decimal TaxableAmount { get; set; }
    public decimal Cgst { get; set; }
    public decimal Sgst { get; set; }
    public decimal Igst { get; set; }
    public decimal TotalAmount { get; set; }
    public int CreatedByUserId { get; set; }
    public List<PurchaseReturnLine> Lines { get; set; } = new();
}
public class PurchaseReturnLine : Entity
{
    public int PurchaseReturnId { get; set; }
    public int PurchaseInvoiceLineId { get; set; }
    public int BatchId { get; set; }
    public int GodownId { get; set; }
    [Quantity] public decimal Quantity { get; set; }
    public decimal TaxableAmount { get; set; }
    public decimal TaxAmount { get; set; }
}
public class SchemeClaim : ShopEntity
{
    public int SupplierId { get; set; }
    public string SchemeName { get; set; } = "";
    public DateOnly ClaimDate { get; set; }
    public decimal Amount { get; set; }
    public ClaimStatus Status { get; set; } = ClaimStatus.Claimed;
    public DateOnly? SettledDate { get; set; }
}

/// <summary>Append-only (FR-13). A database trigger rejects UPDATE and DELETE.</summary>
public class StockLedger : ShopEntity
{
    public int GodownId { get; set; }
    public int ProductId { get; set; }
    public int BatchId { get; set; }
    public DateOnly DocDate { get; set; }
    public DateTime AtUtc { get; set; }
    public MovementType Type { get; set; }
    [Quantity] public decimal QuantityIn { get; set; }
    [Quantity] public decimal QuantityOut { get; set; }
    [Quantity] public decimal UnitCost { get; set; }
    [Len(30)] public string DocumentType { get; set; } = "";
    public int DocumentId { get; set; }
    [Len(40)] public string DocumentNo { get; set; } = "";
    public int UserId { get; set; }
}
public class StockBalance : ShopEntity
{
    public int GodownId { get; set; }
    public int ProductId { get; set; }
    public int BatchId { get; set; }
    [Quantity] public decimal Quantity { get; set; }
}
public class StockAdjustment : ShopEntity
{
    public int GodownId { get; set; }
    public int BatchId { get; set; }
    public AdjustmentReason Reason { get; set; }
    /// <summary>Signed change in base units. Negative removes stock.</summary>
    [Quantity] public decimal QuantityChange { get; set; }
    public int? TargetBatchId { get; set; }
    [Quantity] public decimal TargetQuantity { get; set; }
    [Len(500)] public string Notes { get; set; } = "";
    public WorkflowStatus Status { get; set; } = WorkflowStatus.Pending;
    public int CreatedByUserId { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public int? DecidedByUserId { get; set; }
    public DateTime? DecidedAtUtc { get; set; }
}

public class SalesInvoice : ShopEntity
{
    public int FinancialYearId { get; set; }
    [Len(40)] public string DocNumber { get; set; } = "";
    public DateOnly InvoiceDate { get; set; }
    public DateTime EnteredAtUtc { get; set; }
    public int? FarmerId { get; set; }
    public string BuyerName { get; set; } = "";
    [Len(15)] public string? BuyerMobile { get; set; }
    public Season Season { get; set; }
    public int SeasonYear { get; set; }
    public DateOnly? DueDate { get; set; }
    public decimal GrossAmount { get; set; }
    public decimal DiscountAmount { get; set; }
    public decimal TaxableAmount { get; set; }
    public decimal Cgst { get; set; }
    public decimal Sgst { get; set; }
    public decimal TotalAmount { get; set; }
    public decimal CreditAmount { get; set; }
    public DocStatus Status { get; set; } = DocStatus.Posted;
    public PosStatus PosStatus { get; set; } = PosStatus.NotRequired;
    [Len(60)] public string? BookingRef { get; set; }
    public bool IsBackdated { get; set; }
    [Len(500)] public string? OverrideReason { get; set; }
    public int? ApprovalRequestId { get; set; }
    public int CreatedByUserId { get; set; }
    public DateTime? CancelledAtUtc { get; set; }
    public DateOnly? CancelledOn { get; set; }
    [Len(500)] public string? CancelReason { get; set; }
    public PosTreatment CancelPosTreatment { get; set; } = PosTreatment.NotRequired;
    [Len(500)] public string? CancelPosNote { get; set; }
    public List<SalesInvoiceLine> Lines { get; set; } = new();
    public List<SalesPayment> Payments { get; set; } = new();
}
/// <summary>Price, HSN, tax rate and cost are copied here at posting time.</summary>
public class SalesInvoiceLine : Entity
{
    public int SalesInvoiceId { get; set; }
    public int ProductId { get; set; }
    public int BatchId { get; set; }
    public int GodownId { get; set; }
    [Len(20)] public string UnitName { get; set; } = "";
    [Quantity] public decimal UnitsPerBase { get; set; } = 1;
    [Quantity] public decimal Quantity { get; set; }
    [Quantity] public decimal BaseQuantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal MaxUnitPrice { get; set; }
    public decimal DiscountAmount { get; set; }
    [Len(10)] public string HsnCode { get; set; } = "";
    public decimal TaxRatePercent { get; set; }
    public decimal TaxableAmount { get; set; }
    public decimal Cgst { get; set; }
    public decimal Sgst { get; set; }
    public decimal LineTotal { get; set; }
    [Quantity] public decimal UnitCost { get; set; }
    public bool IsSubsidised { get; set; }
}
public class SalesPayment : Entity
{
    public int SalesInvoiceId { get; set; }
    public PaymentMode Mode { get; set; }
    public decimal Amount { get; set; }
    [Len(60)] public string? Reference { get; set; }
}
/// <summary>One government PoS transaction, linked to the bill that holds its lines. Reference is unique.</summary>
public class PosReference : ShopEntity
{
    [Len(60)] public string Reference { get; set; } = "";
    public int SalesInvoiceId { get; set; }
    public DateOnly TransactionDate { get; set; }
    public DateTime RecordedAtUtc { get; set; }
    [Len(500)] public string? ReconciliationNote { get; set; }
}
public class FertilizerBooking : ShopEntity
{
    [Len(60)] public string BookingRef { get; set; } = "";
    public int FarmerId { get; set; }
    [Len(40)] public string PassbookNumber { get; set; } = "";
    public DateTime BookedAtUtc { get; set; }
    public DateTime ExpiresAtUtc { get; set; }
    public int? SalesInvoiceId { get; set; }
}
/// <summary>Quantities are in base units (bags). Null ProductId applies to every subsidised product of the category.</summary>
public class PurchaseLimitRule : Entity
{
    public int? ProductId { get; set; }
    public CategoryType? Category { get; set; }
    [Len(5)] public string StateCode { get; set; } = "TS";
    public LimitBasis Basis { get; set; }
    [Quantity] public decimal MaxQuantity { get; set; }
    public DateOnly EffectiveFrom { get; set; }
    public DateOnly? EffectiveTo { get; set; }
    public string Description { get; set; } = "";
}
public class HeldBill : ShopEntity
{
    public string Label { get; set; } = "";
    [Len(0)] public string PayloadJson { get; set; } = "";
    public int CreatedByUserId { get; set; }
    public DateTime CreatedAtUtc { get; set; }
}
public class SalesReturn : ShopEntity
{
    public int SalesInvoiceId { get; set; }
    [Len(40)] public string DocNumber { get; set; } = "";
    public DateOnly ReturnDate { get; set; }
    [Len(500)] public string Reason { get; set; } = "";
    public decimal TaxableAmount { get; set; }
    public decimal Cgst { get; set; }
    public decimal Sgst { get; set; }
    public decimal TotalAmount { get; set; }
    public decimal DueAdjusted { get; set; }
    public decimal RefundAmount { get; set; }
    /// <summary>Part kept on the farmer's account to settle later bills.</summary>
    public decimal AdvanceAmount { get; set; }
    public int FarmerIdSnapshot { get; set; }
    public PaymentMode? RefundMode { get; set; }
    public PosTreatment PosTreatment { get; set; } = PosTreatment.NotRequired;
    [Len(500)] public string? PosNote { get; set; }
    public int CreatedByUserId { get; set; }
    public List<SalesReturnLine> Lines { get; set; } = new();
}
public class SalesReturnLine : Entity
{
    public int SalesReturnId { get; set; }
    public int SalesInvoiceLineId { get; set; }
    public int BatchId { get; set; }
    public int GodownId { get; set; }
    [Quantity] public decimal BaseQuantity { get; set; }
    public ReturnCondition Condition { get; set; }
    public decimal TaxableAmount { get; set; }
    public decimal Cgst { get; set; }
    public decimal Sgst { get; set; }
    public decimal LineTotal { get; set; }
}
