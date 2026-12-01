using FertErp.Domain;
namespace FertErp.Application;

public static class Perm
{
    public const string Dashboard = "dashboard.view", MastersView = "masters.view", MastersEdit = "masters.edit",
        FarmerEdit = "farmer.edit", PriceEdit = "price.edit", TaxSetup = "tax.setup", UserAdmin = "users.admin",
        SettingsEdit = "settings.edit", Purchase = "purchase.post", PurchaseReturn = "purchase.return",
        StockView = "stock.view", StockAdjust = "stock.adjust", StockApprove = "stock.approve", BatchHold = "stock.hold",
        Sale = "sale.post", SaleReturn = "sale.return", SaleCancelRequest = "sale.cancel.request",
        Approve = "approval.decide", CreditOverride = "credit.override", PosReconcile = "pos.reconcile",
        Receipt = "money.receipt", Payments = "money.payment", DayCloseSubmit = "dayclose.submit",
        DayCloseApprove = "dayclose.approve", Reports = "reports.view", ReportsProfit = "reports.profit",
        ReportsCost = "reports.cost", ReportsAudit = "reports.audit", Export = "reports.export", Import = "data.import",
        ViewPii = "pii.view";

    public static readonly string[] All =
    {
        Dashboard, MastersView, MastersEdit, FarmerEdit, PriceEdit, TaxSetup, UserAdmin, SettingsEdit, Purchase,
        PurchaseReturn, StockView, StockAdjust, StockApprove, BatchHold, Sale, SaleReturn, SaleCancelRequest, Approve,
        CreditOverride, PosReconcile, Receipt, Payments, DayCloseSubmit, DayCloseApprove, Reports, ReportsProfit,
        ReportsCost, ReportsAudit, Export, Import, ViewPii
    };

    /// <summary>Seed values from section 3 of the requirements. The owner can change them later.</summary>
    public static IEnumerable<string> Defaults(UserRole role) => role switch
    {
        UserRole.Owner => All,
        UserRole.Manager => new[] { Dashboard, MastersView, MastersEdit, FarmerEdit, PriceEdit, Purchase, PurchaseReturn,
            StockView, StockAdjust, StockApprove, BatchHold, Sale, SaleReturn, SaleCancelRequest, Approve, PosReconcile,
            Receipt, DayCloseSubmit, DayCloseApprove, Reports, ReportsCost, Export, ViewPii },
        UserRole.BillingOperator => new[] { Dashboard, FarmerEdit, Sale, SaleReturn, SaleCancelRequest, Receipt,
            DayCloseSubmit, ViewPii },
        UserRole.Storekeeper => new[] { Dashboard, MastersView, Purchase, StockView, StockAdjust },
        UserRole.Accountant => new[] { Dashboard, MastersView, StockView, Receipt, Payments, PosReconcile, Reports,
            ReportsCost, ReportsProfit, Export, ViewPii },
        UserRole.Auditor => new[] { Dashboard, MastersView, StockView, Reports, ReportsCost, ReportsProfit, ReportsAudit, Export },
        _ => Array.Empty<string>()
    };
}
