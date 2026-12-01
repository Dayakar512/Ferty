namespace FertErp.Domain;

public enum UserRole { Owner = 1, Manager, BillingOperator, Storekeeper, Accountant, Auditor }
public enum CategoryType { Fertilizer = 1, Seed, Pesticide, Micronutrient, BioInput, Tool }
public enum LicenceType { Fertilizer = 1, Seed, Pesticide }
public enum LicenceStatus { Active = 1, RenewalPending, Suspended }
public enum HoldType { Quarantine = 1, StopSale, Recall, QualitySample }
public enum MovementType { Opening = 1, Purchase, PurchaseReturn, Sale, SaleReturn, SaleCancel, Adjustment, Repack }
public enum PaymentMode { Cash = 1, Upi, Card, Bank, Credit }
public enum DocStatus { Posted = 1, Cancelled }
public enum PosStatus { NotRequired = 1, Pending, Matched, Mismatch }
public enum PosTreatment { NotRequired = 1, Pending, Recorded }
public enum AdjustmentReason { Damage = 1, WeightLoss, CountDifference, Repack, ExpiredWriteOff }
public enum WorkflowStatus { Pending = 1, Approved, Rejected, Used }
public enum ApprovalType { SaleCancellation = 1, Discount, CreditOverride }
public enum Season { Kharif = 1, Rabi }
public enum LimitBasis { BagsPerBuyerPerMonth = 1, BagsPerAcrePerSeason }
public enum AccountType { Asset = 1, Liability, Equity, Income, Expense }
public enum ReturnCondition { Saleable = 1, Unsaleable }
public enum AllocationKind { Receipt = 1, SalesReturn, Reversal }
public enum DayCloseStatus { Submitted = 1, Locked, Rejected }
public enum ClaimStatus { Claimed = 1, Received, Rejected }
public enum MessageChannel { Sms = 1, WhatsApp }
