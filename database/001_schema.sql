-- Fertilizer Retail Shop ERP: SQL Server 2019 or later. Run once on an empty database, before 002_constraints.sql.
-- Generated from the C# entity classes, so column names and types match the application.
SET XACT_ABORT ON;
GO
BEGIN TRANSACTION;

CREATE TABLE dbo.[Companies] (
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_Companies PRIMARY KEY,
    [Name] nvarchar(200) NOT NULL,
    [Gstin] nvarchar(200) NULL,
    [Address] nvarchar(500) NOT NULL,
    [StateCode] nvarchar(200) NOT NULL,
    [Phone] nvarchar(200) NULL
);

CREATE TABLE dbo.[Shops] (
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_Shops PRIMARY KEY,
    [CompanyId] int NOT NULL,
    [Code] nvarchar(20) NOT NULL,
    [Name] nvarchar(200) NOT NULL,
    [NameTelugu] nvarchar(200) NULL,
    [Address] nvarchar(500) NOT NULL,
    [StateCode] nvarchar(5) NOT NULL,
    [Gstin] nvarchar(200) NULL,
    [LockCounter] bigint NOT NULL
);

CREATE TABLE dbo.[Godowns] (
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_Godowns PRIMARY KEY,
    [Name] nvarchar(200) NOT NULL,
    [IsQuarantine] bit NOT NULL,
    [IsActive] bit NOT NULL,
    [ShopId] int NOT NULL
);

CREATE TABLE dbo.[FinancialYears] (
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_FinancialYears PRIMARY KEY,
    [Code] nvarchar(10) NOT NULL,
    [StartDate] date NOT NULL,
    [EndDate] date NOT NULL,
    [IsClosed] bit NOT NULL
);

CREATE TABLE dbo.[NumberSeries] (
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_NumberSeries PRIMARY KEY,
    [FinancialYearId] int NOT NULL,
    [DocType] nvarchar(20) NOT NULL,
    [Prefix] nvarchar(20) NOT NULL,
    [NextNumber] int NOT NULL,
    [ShopId] int NOT NULL
);

CREATE TABLE dbo.[Licences] (
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_Licences PRIMARY KEY,
    [Type] int NOT NULL,
    [Number] nvarchar(200) NOT NULL,
    [Authority] nvarchar(200) NULL,
    [ValidFrom] date NOT NULL,
    [ValidTo] date NOT NULL,
    [Status] int NOT NULL,
    [ScanPath] nvarchar(500) NULL,
    [RenewalProofPath] nvarchar(500) NULL,
    [ShopId] int NOT NULL
);

CREATE TABLE dbo.[SourceCertificates] (
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_SourceCertificates PRIMARY KEY,
    [SupplierId] int NOT NULL,
    [Type] int NOT NULL,
    [Number] nvarchar(200) NOT NULL,
    [ValidTo] date NOT NULL,
    [ScanPath] nvarchar(500) NULL,
    [ShopId] int NOT NULL
);

CREATE TABLE dbo.[Settings] (
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_Settings PRIMARY KEY,
    [ShopId] int NULL,
    [Key] nvarchar(100) NOT NULL,
    [Value] nvarchar(500) NOT NULL,
    [EffectiveFrom] date NOT NULL
);

CREATE TABLE dbo.[Notifications] (
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_Notifications PRIMARY KEY,
    [Kind] nvarchar(30) NOT NULL,
    [Message] nvarchar(500) NOT NULL,
    [DedupKey] nvarchar(200) NOT NULL,
    [CreatedAtUtc] datetime2(3) NOT NULL,
    [IsRead] bit NOT NULL,
    [ShopId] int NOT NULL
);

CREATE TABLE dbo.[Users] (
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_Users PRIMARY KEY,
    [UserName] nvarchar(100) NOT NULL,
    [FullName] nvarchar(200) NOT NULL,
    [PasswordHash] nvarchar(500) NOT NULL,
    [Role] int NOT NULL,
    [IsActive] bit NOT NULL,
    [MustChangePassword] bit NOT NULL,
    [FailedCount] int NOT NULL,
    [LockoutUntilUtc] datetime2(3) NULL,
    [SecurityStamp] nvarchar(64) NOT NULL,
    [TotpSecretProtected] nvarchar(500) NULL,
    [TotpEnabled] bit NOT NULL,
    [LastTotpStep] bigint NOT NULL,
    [MaxDiscountPercent] decimal(18,2) NOT NULL
);

CREATE TABLE dbo.[UserShops] (
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_UserShops PRIMARY KEY,
    [UserId] int NOT NULL,
    [ShopId] int NOT NULL
);

CREATE TABLE dbo.[RolePermissions] (
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_RolePermissions PRIMARY KEY,
    [Role] int NOT NULL,
    [Permission] nvarchar(60) NOT NULL
);

CREATE TABLE dbo.[AuditLogs] (
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_AuditLogs PRIMARY KEY,
    [ShopId] int NULL,
    [UserId] int NOT NULL,
    [UserName] nvarchar(100) NOT NULL,
    [AtUtc] datetime2(3) NOT NULL,
    [Action] nvarchar(60) NOT NULL,
    [EntityName] nvarchar(100) NOT NULL,
    [EntityId] nvarchar(50) NOT NULL,
    [OldValues] nvarchar(max) NULL,
    [NewValues] nvarchar(max) NULL
);

CREATE TABLE dbo.[PostedRequests] (
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_PostedRequests PRIMARY KEY,
    [Key] nvarchar(80) NOT NULL,
    [ShopId] int NOT NULL,
    [UserId] int NOT NULL,
    [DocumentType] nvarchar(30) NOT NULL,
    [DocumentId] int NOT NULL,
    [DocumentNo] nvarchar(40) NOT NULL,
    [AtUtc] datetime2(3) NOT NULL
);

CREATE TABLE dbo.[ApprovalRequests] (
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_ApprovalRequests PRIMARY KEY,
    [Type] int NOT NULL,
    [ReferenceId] int NULL,
    [PayloadHash] nvarchar(64) NULL,
    [Summary] nvarchar(500) NOT NULL,
    [Reason] nvarchar(500) NOT NULL,
    [Status] int NOT NULL,
    [RequestedByUserId] int NOT NULL,
    [RequestedAtUtc] datetime2(3) NOT NULL,
    [DecidedByUserId] int NULL,
    [DecidedAtUtc] datetime2(3) NULL,
    [DecisionNote] nvarchar(500) NULL,
    [ShopId] int NOT NULL
);

CREATE TABLE dbo.[Manufacturers] (
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_Manufacturers PRIMARY KEY,
    [Name] nvarchar(200) NOT NULL
);

CREATE TABLE dbo.[Products] (
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_Products PRIMARY KEY,
    [Code] nvarchar(40) NOT NULL,
    [Name] nvarchar(200) NOT NULL,
    [NameTelugu] nvarchar(200) NULL,
    [Category] int NOT NULL,
    [ManufacturerId] int NOT NULL,
    [TechnicalName] nvarchar(200) NULL,
    [Grade] nvarchar(60) NULL,
    [PackSize] decimal(18,3) NOT NULL,
    [PackUnit] nvarchar(20) NOT NULL,
    [BaseUnit] nvarchar(20) NOT NULL,
    [HsnCode] nvarchar(10) NOT NULL,
    [Barcode] nvarchar(60) NULL,
    [IsSubsidised] bit NOT NULL,
    [RequiresBooking] bit NOT NULL,
    [AllowLooseSale] bit NOT NULL,
    [AllowRepack] bit NOT NULL,
    [ReorderLevel] decimal(18,3) NOT NULL,
    [IsActive] bit NOT NULL
);

CREATE TABLE dbo.[UnitConversions] (
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_UnitConversions PRIMARY KEY,
    [ProductId] int NOT NULL,
    [UnitName] nvarchar(20) NOT NULL,
    [UnitsPerBase] decimal(18,3) NOT NULL
);

CREATE TABLE dbo.[TaxRates] (
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_TaxRates PRIMARY KEY,
    [ProductId] int NOT NULL,
    [HsnCode] nvarchar(10) NOT NULL,
    [RatePercent] decimal(18,2) NOT NULL,
    [EffectiveFrom] date NOT NULL
);

CREATE TABLE dbo.[PriceHistory] (
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_PriceHistory PRIMARY KEY,
    [ProductId] int NOT NULL,
    [Mrp] decimal(18,2) NOT NULL,
    [NotifiedMaxPrice] decimal(18,2) NULL,
    [SellingRate] decimal(18,2) NOT NULL,
    [PurchaseRate] decimal(18,2) NOT NULL,
    [EffectiveFrom] date NOT NULL
);

CREATE TABLE dbo.[Batches] (
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_Batches PRIMARY KEY,
    [ProductId] int NOT NULL,
    [BatchNo] nvarchar(60) NOT NULL,
    [MfgDate] date NULL,
    [ExpiryDate] date NULL,
    [Mrp] decimal(18,2) NULL,
    [SupplierId] int NULL,
    [SourceReference] nvarchar(200) NULL
);

CREATE TABLE dbo.[BatchHolds] (
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_BatchHolds PRIMARY KEY,
    [BatchId] int NOT NULL,
    [Type] int NOT NULL,
    [Reason] nvarchar(500) NOT NULL,
    [PlacedByUserId] int NOT NULL,
    [PlacedAtUtc] datetime2(3) NOT NULL,
    [ReleasedByUserId] int NULL,
    [ReleasedAtUtc] datetime2(3) NULL,
    [ReleaseNote] nvarchar(500) NULL,
    [ShopId] int NOT NULL
);

CREATE TABLE dbo.[Farmers] (
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_Farmers PRIMARY KEY,
    [Name] nvarchar(200) NOT NULL,
    [Mobile] nvarchar(15) NOT NULL,
    [Village] nvarchar(200) NOT NULL,
    [PassbookNumber] nvarchar(40) NULL,
    [LandAcres] decimal(18,3) NOT NULL,
    [CreditLimit] decimal(18,2) NOT NULL,
    [GuarantorName] nvarchar(200) NULL,
    [GuarantorMobile] nvarchar(15) NULL,
    [IsActive] bit NOT NULL,
    [LockCounter] bigint NOT NULL
);

CREATE TABLE dbo.[FarmerCrops] (
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_FarmerCrops PRIMARY KEY,
    [FarmerId] int NOT NULL,
    [Crop] nvarchar(60) NOT NULL,
    [Season] int NOT NULL,
    [Acres] decimal(18,3) NOT NULL
);

CREATE TABLE dbo.[Consents] (
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_Consents PRIMARY KEY,
    [FarmerId] int NOT NULL,
    [Channel] int NOT NULL,
    [Granted] bit NOT NULL,
    [AtUtc] datetime2(3) NOT NULL,
    [RecordedByUserId] int NOT NULL
);

CREATE TABLE dbo.[Suppliers] (
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_Suppliers PRIMARY KEY,
    [Name] nvarchar(200) NOT NULL,
    [Gstin] nvarchar(15) NULL,
    [StateCode] nvarchar(5) NOT NULL,
    [Mobile] nvarchar(15) NULL,
    [LicenceNumber] nvarchar(200) NULL,
    [SourceCertificateNumber] nvarchar(200) NULL,
    [PaymentTermDays] int NOT NULL,
    [BankReference] nvarchar(200) NULL,
    [IsActive] bit NOT NULL
);

CREATE TABLE dbo.[PurchaseInvoices] (
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_PurchaseInvoices PRIMARY KEY,
    [GodownId] int NOT NULL,
    [SupplierId] int NOT NULL,
    [DocNumber] nvarchar(40) NOT NULL,
    [SupplierInvoiceNo] nvarchar(60) NOT NULL,
    [InvoiceDate] date NOT NULL,
    [PostingDate] date NOT NULL,
    [TaxableAmount] decimal(18,2) NOT NULL,
    [Cgst] decimal(18,2) NOT NULL,
    [Sgst] decimal(18,2) NOT NULL,
    [Igst] decimal(18,2) NOT NULL,
    [Freight] decimal(18,2) NOT NULL,
    [Loading] decimal(18,2) NOT NULL,
    [Unloading] decimal(18,2) NOT NULL,
    [ChargesPaidInCash] bit NOT NULL,
    [RoundOff] decimal(18,2) NOT NULL,
    [TotalAmount] decimal(18,2) NOT NULL,
    [CreatedByUserId] int NOT NULL,
    [CreatedAtUtc] datetime2(3) NOT NULL,
    [ShopId] int NOT NULL
);

CREATE TABLE dbo.[PurchaseInvoiceLines] (
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_PurchaseInvoiceLines PRIMARY KEY,
    [PurchaseInvoiceId] int NOT NULL,
    [ProductId] int NOT NULL,
    [BatchId] int NOT NULL,
    [Quantity] decimal(18,3) NOT NULL,
    [FreeQuantity] decimal(18,3) NOT NULL,
    [Rate] decimal(18,2) NOT NULL,
    [HsnCode] nvarchar(10) NOT NULL,
    [TaxRatePercent] decimal(18,2) NOT NULL,
    [TaxableAmount] decimal(18,2) NOT NULL,
    [TaxAmount] decimal(18,2) NOT NULL,
    [LandedCharges] decimal(18,2) NOT NULL,
    [LandedUnitCost] decimal(18,3) NOT NULL
);

CREATE TABLE dbo.[PurchaseReturns] (
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_PurchaseReturns PRIMARY KEY,
    [PurchaseInvoiceId] int NOT NULL,
    [SupplierId] int NOT NULL,
    [DocNumber] nvarchar(40) NOT NULL,
    [ReturnDate] date NOT NULL,
    [Reason] nvarchar(500) NOT NULL,
    [TaxableAmount] decimal(18,2) NOT NULL,
    [Cgst] decimal(18,2) NOT NULL,
    [Sgst] decimal(18,2) NOT NULL,
    [Igst] decimal(18,2) NOT NULL,
    [TotalAmount] decimal(18,2) NOT NULL,
    [CreatedByUserId] int NOT NULL,
    [ShopId] int NOT NULL
);

CREATE TABLE dbo.[PurchaseReturnLines] (
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_PurchaseReturnLines PRIMARY KEY,
    [PurchaseReturnId] int NOT NULL,
    [PurchaseInvoiceLineId] int NOT NULL,
    [BatchId] int NOT NULL,
    [GodownId] int NOT NULL,
    [Quantity] decimal(18,3) NOT NULL,
    [TaxableAmount] decimal(18,2) NOT NULL,
    [TaxAmount] decimal(18,2) NOT NULL
);

CREATE TABLE dbo.[SchemeClaims] (
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_SchemeClaims PRIMARY KEY,
    [SupplierId] int NOT NULL,
    [SchemeName] nvarchar(200) NOT NULL,
    [ClaimDate] date NOT NULL,
    [Amount] decimal(18,2) NOT NULL,
    [Status] int NOT NULL,
    [SettledDate] date NULL,
    [ShopId] int NOT NULL
);

CREATE TABLE dbo.[StockLedger] (
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_StockLedger PRIMARY KEY,
    [GodownId] int NOT NULL,
    [ProductId] int NOT NULL,
    [BatchId] int NOT NULL,
    [DocDate] date NOT NULL,
    [AtUtc] datetime2(3) NOT NULL,
    [Type] int NOT NULL,
    [QuantityIn] decimal(18,3) NOT NULL,
    [QuantityOut] decimal(18,3) NOT NULL,
    [UnitCost] decimal(18,3) NOT NULL,
    [DocumentType] nvarchar(30) NOT NULL,
    [DocumentId] int NOT NULL,
    [DocumentNo] nvarchar(40) NOT NULL,
    [UserId] int NOT NULL,
    [ShopId] int NOT NULL
);

CREATE TABLE dbo.[StockBalances] (
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_StockBalances PRIMARY KEY,
    [GodownId] int NOT NULL,
    [ProductId] int NOT NULL,
    [BatchId] int NOT NULL,
    [Quantity] decimal(18,3) NOT NULL,
    [ShopId] int NOT NULL
);

CREATE TABLE dbo.[StockAdjustments] (
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_StockAdjustments PRIMARY KEY,
    [GodownId] int NOT NULL,
    [BatchId] int NOT NULL,
    [Reason] int NOT NULL,
    [QuantityChange] decimal(18,3) NOT NULL,
    [TargetBatchId] int NULL,
    [TargetQuantity] decimal(18,3) NOT NULL,
    [Notes] nvarchar(500) NOT NULL,
    [Status] int NOT NULL,
    [CreatedByUserId] int NOT NULL,
    [CreatedAtUtc] datetime2(3) NOT NULL,
    [DecidedByUserId] int NULL,
    [DecidedAtUtc] datetime2(3) NULL,
    [ShopId] int NOT NULL
);

CREATE TABLE dbo.[SalesInvoices] (
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_SalesInvoices PRIMARY KEY,
    [FinancialYearId] int NOT NULL,
    [DocNumber] nvarchar(40) NOT NULL,
    [InvoiceDate] date NOT NULL,
    [EnteredAtUtc] datetime2(3) NOT NULL,
    [FarmerId] int NULL,
    [BuyerName] nvarchar(200) NOT NULL,
    [BuyerMobile] nvarchar(15) NULL,
    [Season] int NOT NULL,
    [SeasonYear] int NOT NULL,
    [DueDate] date NULL,
    [GrossAmount] decimal(18,2) NOT NULL,
    [DiscountAmount] decimal(18,2) NOT NULL,
    [TaxableAmount] decimal(18,2) NOT NULL,
    [Cgst] decimal(18,2) NOT NULL,
    [Sgst] decimal(18,2) NOT NULL,
    [TotalAmount] decimal(18,2) NOT NULL,
    [CreditAmount] decimal(18,2) NOT NULL,
    [Status] int NOT NULL,
    [PosStatus] int NOT NULL,
    [BookingRef] nvarchar(60) NULL,
    [IsBackdated] bit NOT NULL,
    [OverrideReason] nvarchar(500) NULL,
    [ApprovalRequestId] int NULL,
    [CreatedByUserId] int NOT NULL,
    [CancelledAtUtc] datetime2(3) NULL,
    [CancelledOn] date NULL,
    [CancelReason] nvarchar(500) NULL,
    [CancelPosTreatment] int NOT NULL,
    [CancelPosNote] nvarchar(500) NULL,
    [ShopId] int NOT NULL
);

CREATE TABLE dbo.[SalesInvoiceLines] (
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_SalesInvoiceLines PRIMARY KEY,
    [SalesInvoiceId] int NOT NULL,
    [ProductId] int NOT NULL,
    [BatchId] int NOT NULL,
    [GodownId] int NOT NULL,
    [UnitName] nvarchar(20) NOT NULL,
    [UnitsPerBase] decimal(18,3) NOT NULL,
    [Quantity] decimal(18,3) NOT NULL,
    [BaseQuantity] decimal(18,3) NOT NULL,
    [UnitPrice] decimal(18,2) NOT NULL,
    [MaxUnitPrice] decimal(18,2) NOT NULL,
    [DiscountAmount] decimal(18,2) NOT NULL,
    [HsnCode] nvarchar(10) NOT NULL,
    [TaxRatePercent] decimal(18,2) NOT NULL,
    [TaxableAmount] decimal(18,2) NOT NULL,
    [Cgst] decimal(18,2) NOT NULL,
    [Sgst] decimal(18,2) NOT NULL,
    [LineTotal] decimal(18,2) NOT NULL,
    [UnitCost] decimal(18,3) NOT NULL,
    [IsSubsidised] bit NOT NULL
);

CREATE TABLE dbo.[SalesPayments] (
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_SalesPayments PRIMARY KEY,
    [SalesInvoiceId] int NOT NULL,
    [Mode] int NOT NULL,
    [Amount] decimal(18,2) NOT NULL,
    [Reference] nvarchar(60) NULL
);

CREATE TABLE dbo.[PosReferences] (
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_PosReferences PRIMARY KEY,
    [Reference] nvarchar(60) NOT NULL,
    [SalesInvoiceId] int NOT NULL,
    [TransactionDate] date NOT NULL,
    [RecordedAtUtc] datetime2(3) NOT NULL,
    [ReconciliationNote] nvarchar(500) NULL,
    [ShopId] int NOT NULL
);

CREATE TABLE dbo.[FertilizerBookings] (
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_FertilizerBookings PRIMARY KEY,
    [BookingRef] nvarchar(60) NOT NULL,
    [FarmerId] int NOT NULL,
    [PassbookNumber] nvarchar(40) NOT NULL,
    [BookedAtUtc] datetime2(3) NOT NULL,
    [ExpiresAtUtc] datetime2(3) NOT NULL,
    [SalesInvoiceId] int NULL,
    [ShopId] int NOT NULL
);

CREATE TABLE dbo.[PurchaseLimitRules] (
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_PurchaseLimitRules PRIMARY KEY,
    [ProductId] int NULL,
    [Category] int NULL,
    [StateCode] nvarchar(5) NOT NULL,
    [Basis] int NOT NULL,
    [MaxQuantity] decimal(18,3) NOT NULL,
    [EffectiveFrom] date NOT NULL,
    [EffectiveTo] date NULL,
    [Description] nvarchar(200) NOT NULL
);

CREATE TABLE dbo.[HeldBills] (
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_HeldBills PRIMARY KEY,
    [Label] nvarchar(200) NOT NULL,
    [PayloadJson] nvarchar(max) NOT NULL,
    [CreatedByUserId] int NOT NULL,
    [CreatedAtUtc] datetime2(3) NOT NULL,
    [ShopId] int NOT NULL
);

CREATE TABLE dbo.[SalesReturns] (
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_SalesReturns PRIMARY KEY,
    [SalesInvoiceId] int NOT NULL,
    [DocNumber] nvarchar(40) NOT NULL,
    [ReturnDate] date NOT NULL,
    [Reason] nvarchar(500) NOT NULL,
    [TaxableAmount] decimal(18,2) NOT NULL,
    [Cgst] decimal(18,2) NOT NULL,
    [Sgst] decimal(18,2) NOT NULL,
    [TotalAmount] decimal(18,2) NOT NULL,
    [DueAdjusted] decimal(18,2) NOT NULL,
    [RefundAmount] decimal(18,2) NOT NULL,
    [AdvanceAmount] decimal(18,2) NOT NULL,
    [FarmerIdSnapshot] int NOT NULL,
    [RefundMode] int NULL,
    [PosTreatment] int NOT NULL,
    [PosNote] nvarchar(500) NULL,
    [CreatedByUserId] int NOT NULL,
    [ShopId] int NOT NULL
);

CREATE TABLE dbo.[SalesReturnLines] (
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_SalesReturnLines PRIMARY KEY,
    [SalesReturnId] int NOT NULL,
    [SalesInvoiceLineId] int NOT NULL,
    [BatchId] int NOT NULL,
    [GodownId] int NOT NULL,
    [BaseQuantity] decimal(18,3) NOT NULL,
    [Condition] int NOT NULL,
    [TaxableAmount] decimal(18,2) NOT NULL,
    [Cgst] decimal(18,2) NOT NULL,
    [Sgst] decimal(18,2) NOT NULL,
    [LineTotal] decimal(18,2) NOT NULL
);

CREATE TABLE dbo.[Receipts] (
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_Receipts PRIMARY KEY,
    [DocNumber] nvarchar(40) NOT NULL,
    [ReceiptDate] date NOT NULL,
    [FarmerId] int NOT NULL,
    [Mode] int NOT NULL,
    [Amount] decimal(18,2) NOT NULL,
    [Reference] nvarchar(60) NULL,
    [Notes] nvarchar(500) NULL,
    [CreatedByUserId] int NOT NULL,
    [ShopId] int NOT NULL
);

CREATE TABLE dbo.[OpeningDues] (
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_OpeningDues PRIMARY KEY,
    [FarmerId] int NOT NULL,
    [Amount] decimal(18,2) NOT NULL,
    [AsOfDate] date NOT NULL,
    [DueDate] date NOT NULL,
    [Season] int NOT NULL,
    [SeasonYear] int NOT NULL,
    [ShopId] int NOT NULL
);

CREATE TABLE dbo.[Allocations] (
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_Allocations PRIMARY KEY,
    [FarmerId] int NOT NULL,
    [SalesInvoiceId] int NULL,
    [OpeningDueId] int NULL,
    [ReceiptId] int NULL,
    [SalesReturnId] int NULL,
    [Kind] int NOT NULL,
    [Amount] decimal(18,2) NOT NULL,
    [AllocationDate] date NOT NULL,
    [ShopId] int NOT NULL
);

CREATE TABLE dbo.[SupplierPayments] (
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_SupplierPayments PRIMARY KEY,
    [DocNumber] nvarchar(40) NOT NULL,
    [PaymentDate] date NOT NULL,
    [SupplierId] int NOT NULL,
    [Mode] int NOT NULL,
    [Amount] decimal(18,2) NOT NULL,
    [Reference] nvarchar(60) NULL,
    [CreatedByUserId] int NOT NULL,
    [ShopId] int NOT NULL
);

CREATE TABLE dbo.[Expenses] (
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_Expenses PRIMARY KEY,
    [DocNumber] nvarchar(40) NOT NULL,
    [ExpenseDate] date NOT NULL,
    [Head] nvarchar(60) NOT NULL,
    [Mode] int NOT NULL,
    [Amount] decimal(18,2) NOT NULL,
    [Narration] nvarchar(500) NOT NULL,
    [CreatedByUserId] int NOT NULL,
    [ShopId] int NOT NULL
);

CREATE TABLE dbo.[Accounts] (
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_Accounts PRIMARY KEY,
    [Code] nvarchar(10) NOT NULL,
    [Name] nvarchar(200) NOT NULL,
    [Type] int NOT NULL
);

CREATE TABLE dbo.[JournalEntries] (
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_JournalEntries PRIMARY KEY,
    [EntryDate] date NOT NULL,
    [DocumentType] nvarchar(30) NOT NULL,
    [DocumentId] int NOT NULL,
    [DocumentNo] nvarchar(40) NOT NULL,
    [Narration] nvarchar(500) NOT NULL,
    [CreatedByUserId] int NOT NULL,
    [CreatedAtUtc] datetime2(3) NOT NULL,
    [ShopId] int NOT NULL
);

CREATE TABLE dbo.[JournalLines] (
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_JournalLines PRIMARY KEY,
    [JournalEntryId] int NOT NULL,
    [AccountId] int NOT NULL,
    [Debit] decimal(18,2) NOT NULL,
    [Credit] decimal(18,2) NOT NULL,
    [FarmerId] int NULL,
    [SupplierId] int NULL
);

CREATE TABLE dbo.[DayCloses] (
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_DayCloses PRIMARY KEY,
    [BusinessDate] date NOT NULL,
    [Denominations] nvarchar(500) NOT NULL,
    [OpeningCash] decimal(18,2) NOT NULL,
    [ExpectedCash] decimal(18,2) NOT NULL,
    [CountedCash] decimal(18,2) NOT NULL,
    [ExpectedUpi] decimal(18,2) NOT NULL,
    [ActualUpi] decimal(18,2) NOT NULL,
    [ExpectedCard] decimal(18,2) NOT NULL,
    [ActualCard] decimal(18,2) NOT NULL,
    [DifferenceReason] nvarchar(500) NULL,
    [Status] int NOT NULL,
    [SubmittedByUserId] int NOT NULL,
    [SubmittedAtUtc] datetime2(3) NOT NULL,
    [ApprovedByUserId] int NULL,
    [ApprovedAtUtc] datetime2(3) NULL,
    [ShopId] int NOT NULL
);

CREATE TABLE dbo.[StockReconciliations] (
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_StockReconciliations PRIMARY KEY,
    [BusinessDate] date NOT NULL,
    [ProductId] int NOT NULL,
    [BookQuantity] decimal(18,3) NOT NULL,
    [PhysicalQuantity] decimal(18,3) NOT NULL,
    [PosQuantity] decimal(18,3) NULL,
    [Explanation] nvarchar(500) NULL,
    [ShopId] int NOT NULL
);

ALTER TABLE dbo.[Shops] ADD CONSTRAINT FK_Shops_CompanyId FOREIGN KEY ([CompanyId]) REFERENCES dbo.[Companies] (Id);
ALTER TABLE dbo.[Godowns] ADD CONSTRAINT FK_Godowns_ShopId FOREIGN KEY ([ShopId]) REFERENCES dbo.[Shops] (Id);
ALTER TABLE dbo.[NumberSeries] ADD CONSTRAINT FK_NumberSeries_FinancialYearId FOREIGN KEY ([FinancialYearId]) REFERENCES dbo.[FinancialYears] (Id);
ALTER TABLE dbo.[NumberSeries] ADD CONSTRAINT FK_NumberSeries_ShopId FOREIGN KEY ([ShopId]) REFERENCES dbo.[Shops] (Id);
ALTER TABLE dbo.[Licences] ADD CONSTRAINT FK_Licences_ShopId FOREIGN KEY ([ShopId]) REFERENCES dbo.[Shops] (Id);
ALTER TABLE dbo.[SourceCertificates] ADD CONSTRAINT FK_SourceCertificates_SupplierId FOREIGN KEY ([SupplierId]) REFERENCES dbo.[Suppliers] (Id);
ALTER TABLE dbo.[SourceCertificates] ADD CONSTRAINT FK_SourceCertificates_ShopId FOREIGN KEY ([ShopId]) REFERENCES dbo.[Shops] (Id);
ALTER TABLE dbo.[Settings] ADD CONSTRAINT FK_Settings_ShopId FOREIGN KEY ([ShopId]) REFERENCES dbo.[Shops] (Id);
ALTER TABLE dbo.[Notifications] ADD CONSTRAINT FK_Notifications_ShopId FOREIGN KEY ([ShopId]) REFERENCES dbo.[Shops] (Id);
ALTER TABLE dbo.[UserShops] ADD CONSTRAINT FK_UserShops_UserId FOREIGN KEY ([UserId]) REFERENCES dbo.[Users] (Id);
ALTER TABLE dbo.[UserShops] ADD CONSTRAINT FK_UserShops_ShopId FOREIGN KEY ([ShopId]) REFERENCES dbo.[Shops] (Id);
ALTER TABLE dbo.[PostedRequests] ADD CONSTRAINT FK_PostedRequests_ShopId FOREIGN KEY ([ShopId]) REFERENCES dbo.[Shops] (Id);
ALTER TABLE dbo.[PostedRequests] ADD CONSTRAINT FK_PostedRequests_UserId FOREIGN KEY ([UserId]) REFERENCES dbo.[Users] (Id);
ALTER TABLE dbo.[ApprovalRequests] ADD CONSTRAINT FK_ApprovalRequests_RequestedByUserId FOREIGN KEY ([RequestedByUserId]) REFERENCES dbo.[Users] (Id);
ALTER TABLE dbo.[ApprovalRequests] ADD CONSTRAINT FK_ApprovalRequests_DecidedByUserId FOREIGN KEY ([DecidedByUserId]) REFERENCES dbo.[Users] (Id);
ALTER TABLE dbo.[ApprovalRequests] ADD CONSTRAINT FK_ApprovalRequests_ShopId FOREIGN KEY ([ShopId]) REFERENCES dbo.[Shops] (Id);
ALTER TABLE dbo.[Products] ADD CONSTRAINT FK_Products_ManufacturerId FOREIGN KEY ([ManufacturerId]) REFERENCES dbo.[Manufacturers] (Id);
ALTER TABLE dbo.[UnitConversions] ADD CONSTRAINT FK_UnitConversions_ProductId FOREIGN KEY ([ProductId]) REFERENCES dbo.[Products] (Id);
ALTER TABLE dbo.[TaxRates] ADD CONSTRAINT FK_TaxRates_ProductId FOREIGN KEY ([ProductId]) REFERENCES dbo.[Products] (Id);
ALTER TABLE dbo.[PriceHistory] ADD CONSTRAINT FK_PriceHistory_ProductId FOREIGN KEY ([ProductId]) REFERENCES dbo.[Products] (Id);
ALTER TABLE dbo.[Batches] ADD CONSTRAINT FK_Batches_ProductId FOREIGN KEY ([ProductId]) REFERENCES dbo.[Products] (Id);
ALTER TABLE dbo.[Batches] ADD CONSTRAINT FK_Batches_SupplierId FOREIGN KEY ([SupplierId]) REFERENCES dbo.[Suppliers] (Id);
ALTER TABLE dbo.[BatchHolds] ADD CONSTRAINT FK_BatchHolds_BatchId FOREIGN KEY ([BatchId]) REFERENCES dbo.[Batches] (Id);
ALTER TABLE dbo.[BatchHolds] ADD CONSTRAINT FK_BatchHolds_PlacedByUserId FOREIGN KEY ([PlacedByUserId]) REFERENCES dbo.[Users] (Id);
ALTER TABLE dbo.[BatchHolds] ADD CONSTRAINT FK_BatchHolds_ReleasedByUserId FOREIGN KEY ([ReleasedByUserId]) REFERENCES dbo.[Users] (Id);
ALTER TABLE dbo.[BatchHolds] ADD CONSTRAINT FK_BatchHolds_ShopId FOREIGN KEY ([ShopId]) REFERENCES dbo.[Shops] (Id);
ALTER TABLE dbo.[FarmerCrops] ADD CONSTRAINT FK_FarmerCrops_FarmerId FOREIGN KEY ([FarmerId]) REFERENCES dbo.[Farmers] (Id);
ALTER TABLE dbo.[Consents] ADD CONSTRAINT FK_Consents_FarmerId FOREIGN KEY ([FarmerId]) REFERENCES dbo.[Farmers] (Id);
ALTER TABLE dbo.[Consents] ADD CONSTRAINT FK_Consents_RecordedByUserId FOREIGN KEY ([RecordedByUserId]) REFERENCES dbo.[Users] (Id);
ALTER TABLE dbo.[PurchaseInvoices] ADD CONSTRAINT FK_PurchaseInvoices_GodownId FOREIGN KEY ([GodownId]) REFERENCES dbo.[Godowns] (Id);
ALTER TABLE dbo.[PurchaseInvoices] ADD CONSTRAINT FK_PurchaseInvoices_SupplierId FOREIGN KEY ([SupplierId]) REFERENCES dbo.[Suppliers] (Id);
ALTER TABLE dbo.[PurchaseInvoices] ADD CONSTRAINT FK_PurchaseInvoices_CreatedByUserId FOREIGN KEY ([CreatedByUserId]) REFERENCES dbo.[Users] (Id);
ALTER TABLE dbo.[PurchaseInvoices] ADD CONSTRAINT FK_PurchaseInvoices_ShopId FOREIGN KEY ([ShopId]) REFERENCES dbo.[Shops] (Id);
ALTER TABLE dbo.[PurchaseInvoiceLines] ADD CONSTRAINT FK_PurchaseInvoiceLines_PurchaseInvoiceId FOREIGN KEY ([PurchaseInvoiceId]) REFERENCES dbo.[PurchaseInvoices] (Id);
ALTER TABLE dbo.[PurchaseInvoiceLines] ADD CONSTRAINT FK_PurchaseInvoiceLines_ProductId FOREIGN KEY ([ProductId]) REFERENCES dbo.[Products] (Id);
ALTER TABLE dbo.[PurchaseInvoiceLines] ADD CONSTRAINT FK_PurchaseInvoiceLines_BatchId FOREIGN KEY ([BatchId]) REFERENCES dbo.[Batches] (Id);
ALTER TABLE dbo.[PurchaseReturns] ADD CONSTRAINT FK_PurchaseReturns_PurchaseInvoiceId FOREIGN KEY ([PurchaseInvoiceId]) REFERENCES dbo.[PurchaseInvoices] (Id);
ALTER TABLE dbo.[PurchaseReturns] ADD CONSTRAINT FK_PurchaseReturns_SupplierId FOREIGN KEY ([SupplierId]) REFERENCES dbo.[Suppliers] (Id);
ALTER TABLE dbo.[PurchaseReturns] ADD CONSTRAINT FK_PurchaseReturns_CreatedByUserId FOREIGN KEY ([CreatedByUserId]) REFERENCES dbo.[Users] (Id);
ALTER TABLE dbo.[PurchaseReturns] ADD CONSTRAINT FK_PurchaseReturns_ShopId FOREIGN KEY ([ShopId]) REFERENCES dbo.[Shops] (Id);
ALTER TABLE dbo.[PurchaseReturnLines] ADD CONSTRAINT FK_PurchaseReturnLines_PurchaseReturnId FOREIGN KEY ([PurchaseReturnId]) REFERENCES dbo.[PurchaseReturns] (Id);
ALTER TABLE dbo.[PurchaseReturnLines] ADD CONSTRAINT FK_PurchaseReturnLines_PurchaseInvoiceLineId FOREIGN KEY ([PurchaseInvoiceLineId]) REFERENCES dbo.[PurchaseInvoiceLines] (Id);
ALTER TABLE dbo.[PurchaseReturnLines] ADD CONSTRAINT FK_PurchaseReturnLines_BatchId FOREIGN KEY ([BatchId]) REFERENCES dbo.[Batches] (Id);
ALTER TABLE dbo.[PurchaseReturnLines] ADD CONSTRAINT FK_PurchaseReturnLines_GodownId FOREIGN KEY ([GodownId]) REFERENCES dbo.[Godowns] (Id);
ALTER TABLE dbo.[SchemeClaims] ADD CONSTRAINT FK_SchemeClaims_SupplierId FOREIGN KEY ([SupplierId]) REFERENCES dbo.[Suppliers] (Id);
ALTER TABLE dbo.[SchemeClaims] ADD CONSTRAINT FK_SchemeClaims_ShopId FOREIGN KEY ([ShopId]) REFERENCES dbo.[Shops] (Id);
ALTER TABLE dbo.[StockLedger] ADD CONSTRAINT FK_StockLedger_GodownId FOREIGN KEY ([GodownId]) REFERENCES dbo.[Godowns] (Id);
ALTER TABLE dbo.[StockLedger] ADD CONSTRAINT FK_StockLedger_ProductId FOREIGN KEY ([ProductId]) REFERENCES dbo.[Products] (Id);
ALTER TABLE dbo.[StockLedger] ADD CONSTRAINT FK_StockLedger_BatchId FOREIGN KEY ([BatchId]) REFERENCES dbo.[Batches] (Id);
ALTER TABLE dbo.[StockLedger] ADD CONSTRAINT FK_StockLedger_UserId FOREIGN KEY ([UserId]) REFERENCES dbo.[Users] (Id);
ALTER TABLE dbo.[StockLedger] ADD CONSTRAINT FK_StockLedger_ShopId FOREIGN KEY ([ShopId]) REFERENCES dbo.[Shops] (Id);
ALTER TABLE dbo.[StockBalances] ADD CONSTRAINT FK_StockBalances_GodownId FOREIGN KEY ([GodownId]) REFERENCES dbo.[Godowns] (Id);
ALTER TABLE dbo.[StockBalances] ADD CONSTRAINT FK_StockBalances_ProductId FOREIGN KEY ([ProductId]) REFERENCES dbo.[Products] (Id);
ALTER TABLE dbo.[StockBalances] ADD CONSTRAINT FK_StockBalances_BatchId FOREIGN KEY ([BatchId]) REFERENCES dbo.[Batches] (Id);
ALTER TABLE dbo.[StockBalances] ADD CONSTRAINT FK_StockBalances_ShopId FOREIGN KEY ([ShopId]) REFERENCES dbo.[Shops] (Id);
ALTER TABLE dbo.[StockAdjustments] ADD CONSTRAINT FK_StockAdjustments_GodownId FOREIGN KEY ([GodownId]) REFERENCES dbo.[Godowns] (Id);
ALTER TABLE dbo.[StockAdjustments] ADD CONSTRAINT FK_StockAdjustments_BatchId FOREIGN KEY ([BatchId]) REFERENCES dbo.[Batches] (Id);
ALTER TABLE dbo.[StockAdjustments] ADD CONSTRAINT FK_StockAdjustments_TargetBatchId FOREIGN KEY ([TargetBatchId]) REFERENCES dbo.[Batches] (Id);
ALTER TABLE dbo.[StockAdjustments] ADD CONSTRAINT FK_StockAdjustments_CreatedByUserId FOREIGN KEY ([CreatedByUserId]) REFERENCES dbo.[Users] (Id);
ALTER TABLE dbo.[StockAdjustments] ADD CONSTRAINT FK_StockAdjustments_DecidedByUserId FOREIGN KEY ([DecidedByUserId]) REFERENCES dbo.[Users] (Id);
ALTER TABLE dbo.[StockAdjustments] ADD CONSTRAINT FK_StockAdjustments_ShopId FOREIGN KEY ([ShopId]) REFERENCES dbo.[Shops] (Id);
ALTER TABLE dbo.[SalesInvoices] ADD CONSTRAINT FK_SalesInvoices_FinancialYearId FOREIGN KEY ([FinancialYearId]) REFERENCES dbo.[FinancialYears] (Id);
ALTER TABLE dbo.[SalesInvoices] ADD CONSTRAINT FK_SalesInvoices_FarmerId FOREIGN KEY ([FarmerId]) REFERENCES dbo.[Farmers] (Id);
ALTER TABLE dbo.[SalesInvoices] ADD CONSTRAINT FK_SalesInvoices_ApprovalRequestId FOREIGN KEY ([ApprovalRequestId]) REFERENCES dbo.[ApprovalRequests] (Id);
ALTER TABLE dbo.[SalesInvoices] ADD CONSTRAINT FK_SalesInvoices_CreatedByUserId FOREIGN KEY ([CreatedByUserId]) REFERENCES dbo.[Users] (Id);
ALTER TABLE dbo.[SalesInvoices] ADD CONSTRAINT FK_SalesInvoices_ShopId FOREIGN KEY ([ShopId]) REFERENCES dbo.[Shops] (Id);
ALTER TABLE dbo.[SalesInvoiceLines] ADD CONSTRAINT FK_SalesInvoiceLines_SalesInvoiceId FOREIGN KEY ([SalesInvoiceId]) REFERENCES dbo.[SalesInvoices] (Id);
ALTER TABLE dbo.[SalesInvoiceLines] ADD CONSTRAINT FK_SalesInvoiceLines_ProductId FOREIGN KEY ([ProductId]) REFERENCES dbo.[Products] (Id);
ALTER TABLE dbo.[SalesInvoiceLines] ADD CONSTRAINT FK_SalesInvoiceLines_BatchId FOREIGN KEY ([BatchId]) REFERENCES dbo.[Batches] (Id);
ALTER TABLE dbo.[SalesInvoiceLines] ADD CONSTRAINT FK_SalesInvoiceLines_GodownId FOREIGN KEY ([GodownId]) REFERENCES dbo.[Godowns] (Id);
ALTER TABLE dbo.[SalesPayments] ADD CONSTRAINT FK_SalesPayments_SalesInvoiceId FOREIGN KEY ([SalesInvoiceId]) REFERENCES dbo.[SalesInvoices] (Id);
ALTER TABLE dbo.[PosReferences] ADD CONSTRAINT FK_PosReferences_SalesInvoiceId FOREIGN KEY ([SalesInvoiceId]) REFERENCES dbo.[SalesInvoices] (Id);
ALTER TABLE dbo.[PosReferences] ADD CONSTRAINT FK_PosReferences_ShopId FOREIGN KEY ([ShopId]) REFERENCES dbo.[Shops] (Id);
ALTER TABLE dbo.[FertilizerBookings] ADD CONSTRAINT FK_FertilizerBookings_FarmerId FOREIGN KEY ([FarmerId]) REFERENCES dbo.[Farmers] (Id);
ALTER TABLE dbo.[FertilizerBookings] ADD CONSTRAINT FK_FertilizerBookings_SalesInvoiceId FOREIGN KEY ([SalesInvoiceId]) REFERENCES dbo.[SalesInvoices] (Id);
ALTER TABLE dbo.[FertilizerBookings] ADD CONSTRAINT FK_FertilizerBookings_ShopId FOREIGN KEY ([ShopId]) REFERENCES dbo.[Shops] (Id);
ALTER TABLE dbo.[PurchaseLimitRules] ADD CONSTRAINT FK_PurchaseLimitRules_ProductId FOREIGN KEY ([ProductId]) REFERENCES dbo.[Products] (Id);
ALTER TABLE dbo.[HeldBills] ADD CONSTRAINT FK_HeldBills_CreatedByUserId FOREIGN KEY ([CreatedByUserId]) REFERENCES dbo.[Users] (Id);
ALTER TABLE dbo.[HeldBills] ADD CONSTRAINT FK_HeldBills_ShopId FOREIGN KEY ([ShopId]) REFERENCES dbo.[Shops] (Id);
ALTER TABLE dbo.[SalesReturns] ADD CONSTRAINT FK_SalesReturns_SalesInvoiceId FOREIGN KEY ([SalesInvoiceId]) REFERENCES dbo.[SalesInvoices] (Id);
ALTER TABLE dbo.[SalesReturns] ADD CONSTRAINT FK_SalesReturns_CreatedByUserId FOREIGN KEY ([CreatedByUserId]) REFERENCES dbo.[Users] (Id);
ALTER TABLE dbo.[SalesReturns] ADD CONSTRAINT FK_SalesReturns_ShopId FOREIGN KEY ([ShopId]) REFERENCES dbo.[Shops] (Id);
ALTER TABLE dbo.[SalesReturnLines] ADD CONSTRAINT FK_SalesReturnLines_SalesReturnId FOREIGN KEY ([SalesReturnId]) REFERENCES dbo.[SalesReturns] (Id);
ALTER TABLE dbo.[SalesReturnLines] ADD CONSTRAINT FK_SalesReturnLines_SalesInvoiceLineId FOREIGN KEY ([SalesInvoiceLineId]) REFERENCES dbo.[SalesInvoiceLines] (Id);
ALTER TABLE dbo.[SalesReturnLines] ADD CONSTRAINT FK_SalesReturnLines_BatchId FOREIGN KEY ([BatchId]) REFERENCES dbo.[Batches] (Id);
ALTER TABLE dbo.[SalesReturnLines] ADD CONSTRAINT FK_SalesReturnLines_GodownId FOREIGN KEY ([GodownId]) REFERENCES dbo.[Godowns] (Id);
ALTER TABLE dbo.[Receipts] ADD CONSTRAINT FK_Receipts_FarmerId FOREIGN KEY ([FarmerId]) REFERENCES dbo.[Farmers] (Id);
ALTER TABLE dbo.[Receipts] ADD CONSTRAINT FK_Receipts_CreatedByUserId FOREIGN KEY ([CreatedByUserId]) REFERENCES dbo.[Users] (Id);
ALTER TABLE dbo.[Receipts] ADD CONSTRAINT FK_Receipts_ShopId FOREIGN KEY ([ShopId]) REFERENCES dbo.[Shops] (Id);
ALTER TABLE dbo.[OpeningDues] ADD CONSTRAINT FK_OpeningDues_FarmerId FOREIGN KEY ([FarmerId]) REFERENCES dbo.[Farmers] (Id);
ALTER TABLE dbo.[OpeningDues] ADD CONSTRAINT FK_OpeningDues_ShopId FOREIGN KEY ([ShopId]) REFERENCES dbo.[Shops] (Id);
ALTER TABLE dbo.[Allocations] ADD CONSTRAINT FK_Allocations_FarmerId FOREIGN KEY ([FarmerId]) REFERENCES dbo.[Farmers] (Id);
ALTER TABLE dbo.[Allocations] ADD CONSTRAINT FK_Allocations_SalesInvoiceId FOREIGN KEY ([SalesInvoiceId]) REFERENCES dbo.[SalesInvoices] (Id);
ALTER TABLE dbo.[Allocations] ADD CONSTRAINT FK_Allocations_OpeningDueId FOREIGN KEY ([OpeningDueId]) REFERENCES dbo.[OpeningDues] (Id);
ALTER TABLE dbo.[Allocations] ADD CONSTRAINT FK_Allocations_ReceiptId FOREIGN KEY ([ReceiptId]) REFERENCES dbo.[Receipts] (Id);
ALTER TABLE dbo.[Allocations] ADD CONSTRAINT FK_Allocations_SalesReturnId FOREIGN KEY ([SalesReturnId]) REFERENCES dbo.[SalesReturns] (Id);
ALTER TABLE dbo.[Allocations] ADD CONSTRAINT FK_Allocations_ShopId FOREIGN KEY ([ShopId]) REFERENCES dbo.[Shops] (Id);
ALTER TABLE dbo.[SupplierPayments] ADD CONSTRAINT FK_SupplierPayments_SupplierId FOREIGN KEY ([SupplierId]) REFERENCES dbo.[Suppliers] (Id);
ALTER TABLE dbo.[SupplierPayments] ADD CONSTRAINT FK_SupplierPayments_CreatedByUserId FOREIGN KEY ([CreatedByUserId]) REFERENCES dbo.[Users] (Id);
ALTER TABLE dbo.[SupplierPayments] ADD CONSTRAINT FK_SupplierPayments_ShopId FOREIGN KEY ([ShopId]) REFERENCES dbo.[Shops] (Id);
ALTER TABLE dbo.[Expenses] ADD CONSTRAINT FK_Expenses_CreatedByUserId FOREIGN KEY ([CreatedByUserId]) REFERENCES dbo.[Users] (Id);
ALTER TABLE dbo.[Expenses] ADD CONSTRAINT FK_Expenses_ShopId FOREIGN KEY ([ShopId]) REFERENCES dbo.[Shops] (Id);
ALTER TABLE dbo.[JournalEntries] ADD CONSTRAINT FK_JournalEntries_CreatedByUserId FOREIGN KEY ([CreatedByUserId]) REFERENCES dbo.[Users] (Id);
ALTER TABLE dbo.[JournalEntries] ADD CONSTRAINT FK_JournalEntries_ShopId FOREIGN KEY ([ShopId]) REFERENCES dbo.[Shops] (Id);
ALTER TABLE dbo.[JournalLines] ADD CONSTRAINT FK_JournalLines_JournalEntryId FOREIGN KEY ([JournalEntryId]) REFERENCES dbo.[JournalEntries] (Id);
ALTER TABLE dbo.[JournalLines] ADD CONSTRAINT FK_JournalLines_AccountId FOREIGN KEY ([AccountId]) REFERENCES dbo.[Accounts] (Id);
ALTER TABLE dbo.[JournalLines] ADD CONSTRAINT FK_JournalLines_FarmerId FOREIGN KEY ([FarmerId]) REFERENCES dbo.[Farmers] (Id);
ALTER TABLE dbo.[JournalLines] ADD CONSTRAINT FK_JournalLines_SupplierId FOREIGN KEY ([SupplierId]) REFERENCES dbo.[Suppliers] (Id);
ALTER TABLE dbo.[DayCloses] ADD CONSTRAINT FK_DayCloses_SubmittedByUserId FOREIGN KEY ([SubmittedByUserId]) REFERENCES dbo.[Users] (Id);
ALTER TABLE dbo.[DayCloses] ADD CONSTRAINT FK_DayCloses_ApprovedByUserId FOREIGN KEY ([ApprovedByUserId]) REFERENCES dbo.[Users] (Id);
ALTER TABLE dbo.[DayCloses] ADD CONSTRAINT FK_DayCloses_ShopId FOREIGN KEY ([ShopId]) REFERENCES dbo.[Shops] (Id);
ALTER TABLE dbo.[StockReconciliations] ADD CONSTRAINT FK_StockReconciliations_ProductId FOREIGN KEY ([ProductId]) REFERENCES dbo.[Products] (Id);
ALTER TABLE dbo.[StockReconciliations] ADD CONSTRAINT FK_StockReconciliations_ShopId FOREIGN KEY ([ShopId]) REFERENCES dbo.[Shops] (Id);

COMMIT TRANSACTION;
GO
