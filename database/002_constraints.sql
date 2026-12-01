-- Run after 001_schema.sql: uniqueness, value checks, indexes and the append-only triggers.
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO
CREATE UNIQUE INDEX UX_Shops_1 ON dbo.[Shops] (Code);
CREATE UNIQUE INDEX UX_Users_1 ON dbo.[Users] (UserName);
CREATE UNIQUE INDEX UX_UserShops_1 ON dbo.[UserShops] (UserId,ShopId);
CREATE UNIQUE INDEX UX_RolePermissions_1 ON dbo.[RolePermissions] (Role,Permission);
CREATE UNIQUE INDEX UX_Accounts_1 ON dbo.[Accounts] (Code);
CREATE UNIQUE INDEX UX_FinancialYears_1 ON dbo.[FinancialYears] (Code);
CREATE UNIQUE INDEX UX_NumberSeries_1 ON dbo.[NumberSeries] (ShopId,FinancialYearId,DocType);
CREATE UNIQUE INDEX UX_Godowns_1 ON dbo.[Godowns] (ShopId,Name);
CREATE UNIQUE INDEX UX_Products_1 ON dbo.[Products] (Code);
CREATE UNIQUE INDEX UX_Batches_1 ON dbo.[Batches] (ProductId,BatchNo);
CREATE UNIQUE INDEX UX_UnitConversions_1 ON dbo.[UnitConversions] (ProductId,UnitName);
CREATE UNIQUE INDEX UX_TaxRates_1 ON dbo.[TaxRates] (ProductId,EffectiveFrom);
CREATE UNIQUE INDEX UX_PriceHistory_1 ON dbo.[PriceHistory] (ProductId,EffectiveFrom);
CREATE UNIQUE INDEX UX_SalesInvoices_1 ON dbo.[SalesInvoices] (ShopId,FinancialYearId,DocNumber);
CREATE UNIQUE INDEX UX_PurchaseInvoices_1 ON dbo.[PurchaseInvoices] (ShopId,DocNumber);
CREATE UNIQUE INDEX UX_PurchaseInvoices_2 ON dbo.[PurchaseInvoices] (SupplierId,SupplierInvoiceNo);
CREATE UNIQUE INDEX UX_PurchaseReturns_1 ON dbo.[PurchaseReturns] (ShopId,DocNumber);
CREATE UNIQUE INDEX UX_SalesReturns_1 ON dbo.[SalesReturns] (ShopId,DocNumber);
CREATE UNIQUE INDEX UX_Receipts_1 ON dbo.[Receipts] (ShopId,DocNumber);
CREATE UNIQUE INDEX UX_SupplierPayments_1 ON dbo.[SupplierPayments] (ShopId,DocNumber);
CREATE UNIQUE INDEX UX_Expenses_1 ON dbo.[Expenses] (ShopId,DocNumber);
CREATE UNIQUE INDEX UX_PosReferences_1 ON dbo.[PosReferences] (Reference);
CREATE UNIQUE INDEX UX_FertilizerBookings_1 ON dbo.[FertilizerBookings] (ShopId,BookingRef);
CREATE UNIQUE INDEX UX_StockBalances_1 ON dbo.[StockBalances] (ShopId,GodownId,BatchId);
CREATE UNIQUE INDEX UX_PostedRequests_1 ON dbo.[PostedRequests] ([Key]);
CREATE UNIQUE INDEX UX_Notifications_1 ON dbo.[Notifications] (DedupKey);
CREATE UNIQUE INDEX UX_Products_Barcode ON dbo.Products (Barcode) WHERE Barcode IS NOT NULL;
CREATE UNIQUE INDEX UX_DayCloses_Active ON dbo.DayCloses (ShopId, BusinessDate) WHERE [Status] <> 3;
GO
ALTER TABLE dbo.[Shops] ADD CONSTRAINT CK_Shops_1 CHECK (LEN(Code) BETWEEN 1 AND 3);
ALTER TABLE dbo.[StockBalances] ADD CONSTRAINT CK_StockBalances_1 CHECK (Quantity >= 0);
ALTER TABLE dbo.[StockLedger] ADD CONSTRAINT CK_StockLedger_1 CHECK (QuantityIn >= 0 AND QuantityOut >= 0 AND (QuantityIn = 0 OR QuantityOut = 0));
ALTER TABLE dbo.[JournalLines] ADD CONSTRAINT CK_JournalLines_1 CHECK (Debit >= 0 AND Credit >= 0 AND (Debit = 0 OR Credit = 0));
ALTER TABLE dbo.[Allocations] ADD CONSTRAINT CK_Allocations_1 CHECK (Amount <> 0);
ALTER TABLE dbo.[SalesInvoiceLines] ADD CONSTRAINT CK_SalesInvoiceLines_1 CHECK (BaseQuantity > 0 AND UnitPrice > 0 AND UnitPrice <= MaxUnitPrice AND DiscountAmount >= 0);
ALTER TABLE dbo.[SalesPayments] ADD CONSTRAINT CK_SalesPayments_1 CHECK (Amount > 0);
ALTER TABLE dbo.[Receipts] ADD CONSTRAINT CK_Receipts_1 CHECK (Amount > 0);
ALTER TABLE dbo.[SupplierPayments] ADD CONSTRAINT CK_SupplierPayments_1 CHECK (Amount > 0);
ALTER TABLE dbo.[Expenses] ADD CONSTRAINT CK_Expenses_1 CHECK (Amount > 0);
ALTER TABLE dbo.[UnitConversions] ADD CONSTRAINT CK_UnitConversions_1 CHECK (UnitsPerBase > 0);
ALTER TABLE dbo.[PurchaseInvoiceLines] ADD CONSTRAINT CK_PurchaseInvoiceLines_1 CHECK (Quantity > 0 AND FreeQuantity >= 0);
GO
CREATE INDEX IX_SalesInvoices_ShopId_InvoiceDate ON dbo.[SalesInvoices] (ShopId, InvoiceDate);
CREATE INDEX IX_SalesInvoices_FarmerId ON dbo.[SalesInvoices] (FarmerId);
CREATE INDEX IX_SalesInvoiceLines_SalesInvoiceId ON dbo.[SalesInvoiceLines] (SalesInvoiceId);
CREATE INDEX IX_SalesPayments_SalesInvoiceId ON dbo.[SalesPayments] (SalesInvoiceId);
CREATE INDEX IX_StockLedger_ShopId_ProductId_DocDate ON dbo.[StockLedger] (ShopId, ProductId, DocDate);
CREATE INDEX IX_StockLedger_ShopId_BatchId ON dbo.[StockLedger] (ShopId, BatchId);
CREATE INDEX IX_JournalEntries_ShopId_EntryDate ON dbo.[JournalEntries] (ShopId, EntryDate);
CREATE INDEX IX_JournalLines_JournalEntryId ON dbo.[JournalLines] (JournalEntryId);
CREATE INDEX IX_JournalLines_AccountId_FarmerId ON dbo.[JournalLines] (AccountId, FarmerId);
CREATE INDEX IX_JournalLines_AccountId_SupplierId ON dbo.[JournalLines] (AccountId, SupplierId);
CREATE INDEX IX_Allocations_FarmerId ON dbo.[Allocations] (FarmerId);
CREATE INDEX IX_Allocations_ShopId ON dbo.[Allocations] (ShopId);
CREATE INDEX IX_Products_Name ON dbo.[Products] (Name);
CREATE INDEX IX_Farmers_Mobile ON dbo.[Farmers] (Mobile);
CREATE INDEX IX_Farmers_Village ON dbo.[Farmers] (Village);
CREATE INDEX IX_AuditLogs_AtUtc ON dbo.[AuditLogs] (AtUtc);
GO
CREATE TRIGGER dbo.TR_AuditLogs_AppendOnly ON dbo.[AuditLogs] AFTER UPDATE, DELETE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM deleted)
    BEGIN
        ROLLBACK TRANSACTION;
        THROW 50001, 'AuditLogs is append-only.', 1;
    END
END
GO
CREATE TRIGGER dbo.TR_StockLedger_AppendOnly ON dbo.[StockLedger] AFTER UPDATE, DELETE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM deleted)
    BEGIN
        ROLLBACK TRANSACTION;
        THROW 50001, 'StockLedger is append-only.', 1;
    END
END
GO
CREATE TRIGGER dbo.TR_JournalEntries_AppendOnly ON dbo.[JournalEntries] AFTER UPDATE, DELETE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM deleted)
    BEGIN
        ROLLBACK TRANSACTION;
        THROW 50001, 'JournalEntries is append-only.', 1;
    END
END
GO
CREATE TRIGGER dbo.TR_JournalLines_AppendOnly ON dbo.[JournalLines] AFTER UPDATE, DELETE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM deleted)
    BEGIN
        ROLLBACK TRANSACTION;
        THROW 50001, 'JournalLines is append-only.', 1;
    END
END
GO
CREATE TRIGGER dbo.TR_Allocations_AppendOnly ON dbo.[Allocations] AFTER UPDATE, DELETE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM deleted)
    BEGIN
        ROLLBACK TRANSACTION;
        THROW 50001, 'Allocations is append-only.', 1;
    END
END
GO
CREATE TRIGGER dbo.TR_SalesInvoiceLines_AppendOnly ON dbo.[SalesInvoiceLines] AFTER UPDATE, DELETE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM deleted)
    BEGIN
        ROLLBACK TRANSACTION;
        THROW 50001, 'SalesInvoiceLines is append-only.', 1;
    END
END
GO
CREATE TRIGGER dbo.TR_SalesPayments_AppendOnly ON dbo.[SalesPayments] AFTER UPDATE, DELETE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM deleted)
    BEGIN
        ROLLBACK TRANSACTION;
        THROW 50001, 'SalesPayments is append-only.', 1;
    END
END
GO
CREATE TRIGGER dbo.TR_PurchaseInvoiceLines_AppendOnly ON dbo.[PurchaseInvoiceLines] AFTER UPDATE, DELETE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM deleted)
    BEGIN
        ROLLBACK TRANSACTION;
        THROW 50001, 'PurchaseInvoiceLines is append-only.', 1;
    END
END
GO
-- BR-06: a posted bill is never deleted, and only its status and PoS fields may change.
CREATE TRIGGER dbo.TR_SalesInvoices_Protect ON dbo.SalesInvoices AFTER UPDATE, DELETE AS
BEGIN
    SET NOCOUNT ON;
    IF NOT EXISTS (SELECT 1 FROM inserted) AND EXISTS (SELECT 1 FROM deleted)
    BEGIN
        ROLLBACK TRANSACTION;
        THROW 50002, 'Posted bills cannot be deleted.', 1;
    END
    IF UPDATE(ShopId) OR UPDATE(FinancialYearId) OR UPDATE(DocNumber) OR UPDATE(InvoiceDate) OR UPDATE(EnteredAtUtc) OR UPDATE(FarmerId) OR UPDATE(BuyerName) OR UPDATE(GrossAmount) OR UPDATE(DiscountAmount) OR UPDATE(TaxableAmount) OR UPDATE(Cgst) OR UPDATE(Sgst) OR UPDATE(TotalAmount) OR UPDATE(CreditAmount) OR UPDATE(DueDate) OR UPDATE(CreatedByUserId)
    BEGIN
        ROLLBACK TRANSACTION;
        THROW 50003, 'A posted bill cannot be edited. Use cancellation or a credit note.', 1;
    END
END
GO
