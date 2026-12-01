using System.Reflection;
using System.Text.Json;
using FertErp.Application;
using FertErp.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace FertErp.Infrastructure;

public class FertDbContext : DbContext
{
    private readonly ICurrentUser? _user;
    public FertDbContext(DbContextOptions<FertDbContext> options, ICurrentUser? user = null) : base(options) => _user = user;

    public DbSet<Company> Companies => Set<Company>();
    public DbSet<Shop> Shops => Set<Shop>();
    public DbSet<Godown> Godowns => Set<Godown>();
    public DbSet<FinancialYear> FinancialYears => Set<FinancialYear>();
    public DbSet<NumberSeries> NumberSeries => Set<NumberSeries>();
    public DbSet<Licence> Licences => Set<Licence>();
    public DbSet<SourceCertificate> SourceCertificates => Set<SourceCertificate>();
    public DbSet<Setting> Settings => Set<Setting>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<User> Users => Set<User>();
    public DbSet<UserShop> UserShops => Set<UserShop>();
    public DbSet<TrustedDevice> TrustedDevices => Set<TrustedDevice>();
    public DbSet<RolePermission> RolePermissions => Set<RolePermission>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<PostedRequest> PostedRequests => Set<PostedRequest>();
    public DbSet<ApprovalRequest> ApprovalRequests => Set<ApprovalRequest>();
    public DbSet<Manufacturer> Manufacturers => Set<Manufacturer>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<UnitConversion> UnitConversions => Set<UnitConversion>();
    public DbSet<TaxRate> TaxRates => Set<TaxRate>();
    public DbSet<PriceHistory> PriceHistory => Set<PriceHistory>();
    public DbSet<Batch> Batches => Set<Batch>();
    public DbSet<BatchHold> BatchHolds => Set<BatchHold>();
    public DbSet<Farmer> Farmers => Set<Farmer>();
    public DbSet<FarmerCrop> FarmerCrops => Set<FarmerCrop>();
    public DbSet<Consent> Consents => Set<Consent>();
    public DbSet<Supplier> Suppliers => Set<Supplier>();
    public DbSet<PurchaseInvoice> PurchaseInvoices => Set<PurchaseInvoice>();
    public DbSet<PurchaseInvoiceLine> PurchaseInvoiceLines => Set<PurchaseInvoiceLine>();
    public DbSet<PurchaseReturn> PurchaseReturns => Set<PurchaseReturn>();
    public DbSet<PurchaseReturnLine> PurchaseReturnLines => Set<PurchaseReturnLine>();
    public DbSet<SchemeClaim> SchemeClaims => Set<SchemeClaim>();
    public DbSet<StockLedger> StockLedger => Set<StockLedger>();
    public DbSet<StockBalance> StockBalances => Set<StockBalance>();
    public DbSet<StockAdjustment> StockAdjustments => Set<StockAdjustment>();
    public DbSet<SalesInvoice> SalesInvoices => Set<SalesInvoice>();
    public DbSet<SalesInvoiceLine> SalesInvoiceLines => Set<SalesInvoiceLine>();
    public DbSet<SalesPayment> SalesPayments => Set<SalesPayment>();
    public DbSet<PosReference> PosReferences => Set<PosReference>();
    public DbSet<FertilizerBooking> FertilizerBookings => Set<FertilizerBooking>();
    public DbSet<PurchaseLimitRule> PurchaseLimitRules => Set<PurchaseLimitRule>();
    public DbSet<HeldBill> HeldBills => Set<HeldBill>();
    public DbSet<SalesReturn> SalesReturns => Set<SalesReturn>();
    public DbSet<SalesReturnLine> SalesReturnLines => Set<SalesReturnLine>();
    public DbSet<Receipt> Receipts => Set<Receipt>();
    public DbSet<OpeningDue> OpeningDues => Set<OpeningDue>();
    public DbSet<Allocation> Allocations => Set<Allocation>();
    public DbSet<SupplierPayment> SupplierPayments => Set<SupplierPayment>();
    public DbSet<Expense> Expenses => Set<Expense>();
    public DbSet<Account> Accounts => Set<Account>();
    public DbSet<JournalEntry> JournalEntries => Set<JournalEntry>();
    public DbSet<JournalLine> JournalLines => Set<JournalLine>();
    public DbSet<DayClose> DayCloses => Set<DayClose>();
    public DbSet<StockReconciliation> StockReconciliations => Set<StockReconciliation>();

    protected override void ConfigureConventions(ModelConfigurationBuilder builder) =>
        builder.Properties<decimal>().HavePrecision(18, 2);

    protected override void OnModelCreating(ModelBuilder model)
    {
        var entityTypes = typeof(FertDbContext).GetProperties()
            .Where(p => p.PropertyType.IsGenericType && p.PropertyType.GetGenericTypeDefinition() == typeof(DbSet<>))
            .Select(p => (Table: p.Name, Type: p.PropertyType.GetGenericArguments()[0]));
        foreach (var (table, type) in entityTypes)
        {
            var entity = model.Entity(type);
            entity.ToTable(table);
            foreach (var property in type.GetProperties().Where(p => p.GetCustomAttribute<QuantityAttribute>() is not null))
                entity.Property(property.Name).HasPrecision(18, 3);
        }
        // EF Core must know about triggers, or its OUTPUT clause fails on these tables.
        model.Entity<AuditLog>().ToTable("AuditLogs", t => t.HasTrigger("TR_AuditLogs_AppendOnly"));
        model.Entity<StockLedger>().ToTable("StockLedger", t => t.HasTrigger("TR_StockLedger_AppendOnly"));
        model.Entity<JournalEntry>().ToTable("JournalEntries", t => t.HasTrigger("TR_JournalEntries_AppendOnly"));
        model.Entity<JournalLine>().ToTable("JournalLines", t => t.HasTrigger("TR_JournalLines_AppendOnly"));
        model.Entity<Allocation>().ToTable("Allocations", t => t.HasTrigger("TR_Allocations_AppendOnly"));
        model.Entity<SalesInvoiceLine>().ToTable("SalesInvoiceLines", t => t.HasTrigger("TR_SalesInvoiceLines_AppendOnly"));
        model.Entity<PurchaseInvoiceLine>().ToTable("PurchaseInvoiceLines", t => t.HasTrigger("TR_PurchaseInvoiceLines_AppendOnly"));
        model.Entity<SalesInvoice>().ToTable("SalesInvoices", t => t.HasTrigger("TR_SalesInvoices_Protect"));
        model.Entity<SalesPayment>().ToTable("SalesPayments", t => t.HasTrigger("TR_SalesPayments_AppendOnly"));
    }

    // ----- Audit log (FR-37): user, time, old value and new value, saved in the same transaction. -----
    private static readonly HashSet<Type> NotAudited = new()
    {
        typeof(AuditLog), typeof(StockLedger), typeof(StockBalance), typeof(JournalEntry), typeof(JournalLine),
        typeof(PostedRequest), typeof(Notification), typeof(HeldBill), typeof(SalesInvoiceLine), typeof(PurchaseInvoiceLine),
        typeof(TrustedDevice)
    };
    private static readonly HashSet<string> Secret = new() { "PasswordHash", "TotpSecretProtected", "SecurityStamp", "LockCounter" };

    private sealed record Pending(EntityEntry Entry, string Action, string? Old, string? New);

    public override async Task<int> SaveChangesAsync(CancellationToken ct = default)
    {
        var pending = ChangeTracker.Entries()
            .Where(e => !NotAudited.Contains(e.Entity.GetType()) &&
                        e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            .Select(Capture).ToList();
        if (pending.Count == 0) return await base.SaveChangesAsync(ct);

        var own = Database.CurrentTransaction is null ? await Database.BeginTransactionAsync(ct) : null;
        try
        {
            var count = await base.SaveChangesAsync(ct);
            foreach (var p in pending)
                AuditLogs.Add(new AuditLog
                {
                    UserId = _user?.UserId ?? 0, UserName = _user?.UserName ?? "system", AtUtc = DateTime.UtcNow,
                    Action = p.Action, EntityName = p.Entry.Entity.GetType().Name,
                    EntityId = ((Entity)p.Entry.Entity).Id.ToString(), ShopId = (p.Entry.Entity as ShopEntity)?.ShopId,
                    OldValues = p.Old, NewValues = p.New
                });
            await base.SaveChangesAsync(ct);
            if (own is not null) await own.CommitAsync(ct);
            return count;
        }
        finally { if (own is not null) await own.DisposeAsync(); }
    }

    private static Pending Capture(EntityEntry e)
    {
        var props = e.Properties.Where(p => !Secret.Contains(p.Metadata.Name) &&
            (e.State != EntityState.Modified || p.IsModified && !Equals(p.OriginalValue, p.CurrentValue))).ToList();
        string Json(Func<PropertyEntry, object?> value) => JsonSerializer.Serialize(props.ToDictionary(p => p.Metadata.Name, value));
        return new Pending(e, e.State.ToString(),
            e.State == EntityState.Added ? null : Json(p => p.OriginalValue),
            e.State == EntityState.Deleted ? null : Json(p => p.CurrentValue));
    }
}
