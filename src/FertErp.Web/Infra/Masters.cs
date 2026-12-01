using FertErp.Application;
using FertErp.Domain;
using FertErp.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace FertErp.Web.Infra;

public static class Masters
{
    private static Field F(string name, bool required = false, string? label = null, bool list = true, string? permission = null) =>
        new() { Name = name, Required = required, Label = label, InList = list, EditPermission = permission };
    private static Field Pick(string name, Func<FertDbContext, WebCurrentUser, Task<List<Option>>> options, string label, bool required = true) =>
        new() { Name = name, Options = options, Label = label, Required = required };
    private static Field Scan(string name, string label) => new() { Name = name, IsFile = true, Label = label };

    private static List<Option> Opt<T>(IEnumerable<T> rows, Func<T, string> text) where T : Entity =>
        rows.Select(r => new Option(r.Id.ToString(), text(r))).OrderBy(o => o.Text).ToList();
    private static async Task<List<Option>> Companies(FertDbContext db, WebCurrentUser u) => Opt(await db.Companies.AsNoTracking().ToListAsync(), x => x.Name);
    private static async Task<List<Option>> Makers(FertDbContext db, WebCurrentUser u) => Opt(await db.Manufacturers.AsNoTracking().ToListAsync(), x => x.Name);
    private static async Task<List<Option>> ProductList(FertDbContext db, WebCurrentUser u) => Opt(await db.Products.AsNoTracking().ToListAsync(), x => $"{x.Name} ({x.Code})");
    private static async Task<List<Option>> FarmerList(FertDbContext db, WebCurrentUser u) => Opt(await db.Farmers.AsNoTracking().ToListAsync(), x => $"{x.Name}, {x.Village}");
    private static async Task<List<Option>> SupplierList(FertDbContext db, WebCurrentUser u) => Opt(await db.Suppliers.AsNoTracking().ToListAsync(), x => x.Name);
    private static async Task<List<Option>> Years(FertDbContext db, WebCurrentUser u) => Opt(await db.FinancialYears.AsNoTracking().ToListAsync(), x => x.Code);

    public static readonly string[] SettingKeys = { "Booking.ValidityHours" };

    public static readonly List<MasterDefinition> All = new()
    {
        new Master<Company> { Key = "companies", Title = "Company", Group = "Setup", EditPermission = Perm.SettingsEdit,
            Fields = new() { F("Name", true), F("Gstin"), F("Address", true), F("StateCode", true), F("Phone") } },
        new Master<Shop> { Key = "shops", Title = "Shops", Group = "Setup", EditPermission = Perm.SettingsEdit,
            Note = "The shop code (up to 3 characters) starts every bill number. Do not change it after billing starts.",
            Fields = new() { Pick("CompanyId", Companies, "Company"), F("Code", true), F("Name", true), F("NameTelugu"), F("Address", true), F("StateCode", true), F("Gstin") },
            Validate = async (db, x, isNew) =>
            {
                x.Code = x.Code.ToUpperInvariant();
                Guard.That(x.Code.Length is >= 1 and <= 3 && x.Code.All(char.IsLetterOrDigit), "The shop code is 1 to 3 letters or digits.");
                Guard.That(!await db.Shops.AnyAsync(s => s.Code == x.Code && s.Id != x.Id), "That shop code is in use.");
            },
            AfterSave = async (db, user, x, isNew) =>
            {
                if (!isNew) return;
                db.Godowns.AddRange(new Godown { ShopId = x.Id, Name = "Main godown" }, new Godown { ShopId = x.Id, Name = "Quarantine", IsQuarantine = true });
                db.UserShops.Add(new UserShop { UserId = user.UserId, ShopId = x.Id });
                await db.SaveChangesAsync();
            } },
        new Master<Godown> { Key = "godowns", Title = "Godowns", Group = "Setup", EditPermission = Perm.SettingsEdit,
            Fields = new() { F("Name", true), F("IsQuarantine"), F("IsActive") } },
        new Master<FinancialYear> { Key = "years", Title = "Financial years", Group = "Setup", EditPermission = Perm.SettingsEdit,
            Fields = new() { F("Code", true), F("StartDate", true), F("EndDate", true), F("IsClosed") },
            Validate = async (db, x, isNew) =>
            {
                Guard.That(x.EndDate > x.StartDate, "The end date must be after the start date.");
                Guard.That(!await db.FinancialYears.AnyAsync(y => y.Id != x.Id && y.StartDate <= x.EndDate && y.EndDate >= x.StartDate), "Financial years cannot overlap.");
            } },
        new Master<NumberSeries> { Key = "series", Title = "Bill number series", Group = "Setup", EditPermission = Perm.SettingsEdit,
            Note = "Types: INV bill, CRN credit note, PUR purchase, DBN debit note, RCT receipt, SPY supplier payment, EXP expense. A series is created automatically on first use.",
            Fields = new() { Pick("FinancialYearId", Years, "Financial year"), F("DocType", true), F("Prefix", true), F("NextNumber", true) },
            Validate = async (db, x, isNew) =>
            {
                Guard.That(x.Prefix.Length <= 4, "Keep the prefix to 4 characters (GST allows 16 for the whole number).");
                Guard.That(x.NextNumber >= 1, "The next number starts at 1.");
                var old = await db.NumberSeries.AsNoTracking().FirstOrDefaultAsync(s => s.Id == x.Id);
                var used = old is not null && old.NextNumber > 1;
                // BR-07: once used, numbers stay sequential.
                Guard.That(!used || (old!.NextNumber == x.NextNumber && old.Prefix == x.Prefix && old.DocType == x.DocType && old.FinancialYearId == x.FinancialYearId),
                    "A series that has been used cannot be changed.");
            } },
        new Master<Setting> { Key = "settings", Title = "Rule settings", Group = "Setup", EditPermission = Perm.SettingsEdit, AllowEdit = false,
            Note = "Add a new row to change a value from a date (BR-10). Keys: Booking.ValidityHours.",
            Fields = new() { F("Key", true), F("Value", true), F("EffectiveFrom", true) },
            Validate = (db, x, isNew) =>
            {
                Guard.That(Masters.SettingKeys!.Contains(x.Key), "Unknown setting key.");
                Guard.That(int.TryParse(x.Value, out var hours) && hours is > 0 and <= 720, "Enter the hours as a whole number.");
                return Task.CompletedTask;
            } },
        new Master<PurchaseLimitRule> { Key = "limits", Title = "Purchase limits", Group = "Setup", EditPermission = Perm.SettingsEdit,
            Note = "Quantities are in bags. Set either a product or a category. Confirm current limits with the district agriculture officer; none are pre-loaded. To change a limit, end the old rule and add a new one.",
            Fields = new() { Pick("ProductId", ProductList, "Product", false), F("Category"), F("StateCode", true), F("Basis", true), F("MaxQuantity", true), F("EffectiveFrom", true), F("EffectiveTo"), F("Description", true) },
            Validate = (db, x, isNew) =>
            {
                Guard.That((x.ProductId is null) != (x.Category is null) && x.MaxQuantity > 0, "Set a product or a category (not both) and a quantity.");
                return Task.CompletedTask;
            } },

        new Master<Manufacturer> { Key = "manufacturers", Title = "Companies (manufacturers)", Group = "Catalogue", EditPermission = Perm.MastersEdit, Fields = new() { F("Name", true) } },
        new Master<Product> { Key = "products", Title = "Products", Group = "Catalogue", EditPermission = Perm.MastersEdit,
            Note = "After adding a product, add its GST rate and price.",
            Search = (q, s) => q.Where(x => x.Name.Contains(s) || x.Code == s || x.Barcode == s),
            Fields = new() { F("Code", true), F("Name", true), F("NameTelugu", list: false), F("Category", true), Pick("ManufacturerId", Makers, "Company"),
                F("TechnicalName", list: false), F("Grade", list: false), F("PackSize", true, list: false), F("PackUnit", true, list: false), F("BaseUnit", true), F("HsnCode", true, "HSN code"), F("Barcode"),
                F("IsSubsidised", label: "Subsidised"), F("RequiresBooking", list: false), F("AllowLooseSale", list: false), F("AllowRepack", list: false), F("ReorderLevel", list: false), F("IsActive") },
            Validate = async (db, x, isNew) =>
            {
                Guard.That(!await db.Products.AnyAsync(y => y.Code == x.Code && y.Id != x.Id), "That product code is in use.");
                Guard.That(x.Barcode is null || !await db.Products.AnyAsync(y => y.Barcode == x.Barcode && y.Id != x.Id), "That barcode is in use.");
            } },
        new Master<UnitConversion> { Key = "units", Title = "Unit conversions", Group = "Catalogue", EditPermission = Perm.MastersEdit,
            Note = "Units per stock unit: 50 for kg in a 50 kg bag; 0.1 for a box holding 10 packets.",
            Fields = new() { Pick("ProductId", ProductList, "Product"), F("UnitName", true), F("UnitsPerBase", true, "Units per stock unit") },
            Validate = (db, x, isNew) => { Guard.That(x.UnitsPerBase > 0, "The conversion must be above zero."); return Task.CompletedTask; } },
        new Master<TaxRate> { Key = "taxrates", Title = "GST rates", Group = "Catalogue", EditPermission = Perm.TaxSetup, AllowEdit = false,
            Note = "Verify each product's HSN and rate with your CA. Add a new row when a rate changes.",
            Fields = new() { Pick("ProductId", ProductList, "Product"), F("HsnCode", true, "HSN code"), F("RatePercent", true, "Rate %"), F("EffectiveFrom", true) },
            Validate = (db, x, isNew) => { Guard.That(x.RatePercent <= 40, "Check the GST rate."); return Task.CompletedTask; } },
        new Master<PriceHistory> { Key = "prices", Title = "Prices", Group = "Catalogue", EditPermission = Perm.PriceEdit, AllowEdit = false,
            Note = "Per stock unit. MRP, notified maximum and selling rate include GST. Add a new row when a price changes.",
            Fields = new() { Pick("ProductId", ProductList, "Product"), F("Mrp", true, "MRP"), F("NotifiedMaxPrice"), F("SellingRate", true), F("PurchaseRate", permission: Perm.ReportsCost), F("EffectiveFrom", true) },
            Validate = (db, x, isNew) =>
            {
                Guard.That(x.Mrp > 0 && x.SellingRate > 0 && x.SellingRate <= PriceRules.MaxBasePrice(x, null), "The selling rate cannot be above the MRP or notified maximum.");
                return Task.CompletedTask;
            } },

        new Master<Farmer> { Key = "farmers", Title = "Farmers", Group = "Parties", ViewPermission = Perm.FarmerEdit, EditPermission = Perm.FarmerEdit,
            Note = "Do not record Aadhaar numbers. Only the owner or a manager can set a credit limit.",
            Search = (q, s) => q.Where(x => x.Mobile.StartsWith(s) || x.Name.Contains(s) || x.Village.StartsWith(s)),
            Fields = new() { F("Name", true), F("Mobile", true), F("Village", true), F("PassbookNumber"), F("LandAcres"), F("CreditLimit", permission: Perm.Approve),
                F("GuarantorName", list: false), F("GuarantorMobile", list: false), F("IsActive") },
            Validate = (db, x, isNew) =>
            {
                Privacy.RejectAadhaar(x.Name, x.Village, x.PassbookNumber, x.GuarantorName);
                Guard.That(x.Mobile.Length == 10 && x.Mobile.All(char.IsDigit), "Mobile must have 10 digits.");
                return Task.CompletedTask;
            } },
        new Master<FarmerCrop> { Key = "crops", Title = "Farmer crops", Group = "Parties", ViewPermission = Perm.FarmerEdit, EditPermission = Perm.FarmerEdit,
            Fields = new() { Pick("FarmerId", FarmerList, "Farmer"), F("Crop", true), F("Season", true), F("Acres", true) } },
        new Master<Consent> { Key = "consents", Title = "Messaging consent", Group = "Parties", ViewPermission = Perm.FarmerEdit, EditPermission = Perm.FarmerEdit, AllowEdit = false,
            Note = "Each change is a new row, so the history is kept.",
            Fields = new() { Pick("FarmerId", FarmerList, "Farmer"), F("Channel", true), F("Granted") },
            Validate = (db, x, isNew) => { x.AtUtc = DateTime.UtcNow; return Task.CompletedTask; },
            AfterSave = async (db, user, x, isNew) => { x.RecordedByUserId = user.UserId; await db.SaveChangesAsync(); } },
        new Master<Supplier> { Key = "suppliers", Title = "Suppliers", Group = "Parties", EditPermission = Perm.MastersEdit,
            Search = (q, s) => q.Where(x => x.Name.Contains(s)),
            Fields = new() { F("Name", true), F("Gstin"), F("StateCode", true), F("Mobile"), F("LicenceNumber"), F("SourceCertificateNumber", list: false), F("PaymentTermDays"), F("BankReference", list: false), F("IsActive") } },

        new Master<Licence> { Key = "licences", Title = "Licences", Group = "Compliance", EditPermission = Perm.SettingsEdit,
            Note = "Billing for a category stops when its licence lapses. Renewal pending counts only with proof uploaded.",
            Fields = new() { F("Type", true), F("Number", true), F("Authority"), F("ValidFrom", true), F("ValidTo", true), F("Status", true), Scan("ScanPath", "Licence scan"), Scan("RenewalProofPath", "Renewal proof") },
            Validate = (db, x, isNew) =>
            {
                Guard.That(x.ValidTo > x.ValidFrom, "The expiry date must be after the start date.");
                Guard.That(x.Status != LicenceStatus.RenewalPending || x.RenewalProofPath is not null, "Upload proof of the renewal application.");
                return Task.CompletedTask;
            } },
        new Master<SourceCertificate> { Key = "certificates", Title = "Source certificates (Form O)", Group = "Compliance", EditPermission = Perm.MastersEdit,
            Fields = new() { Pick("SupplierId", SupplierList, "Supplier"), F("Type", true), F("Number", true), F("ValidTo", true), Scan("ScanPath", "Certificate scan") } },
        new Master<FertilizerBooking> { Key = "bookings", Title = "Fertilizer bookings", Group = "Compliance", ViewPermission = Perm.Sale, EditPermission = Perm.Sale, AllowEdit = false,
            Note = "Enter times in Indian time. Leave expiry blank to apply the validity setting.",
            Fields = new() { F("BookingRef", true, "Booking ID"), Pick("FarmerId", FarmerList, "Farmer"), F("PassbookNumber", true), F("BookedAtUtc", true, "Booked at"), F("ExpiresAtUtc", label: "Expires at") },
            Validate = async (db, x, isNew) =>
            {
                Privacy.RejectAadhaar(x.BookingRef, x.PassbookNumber);
                Guard.That(x.BookedAtUtc != default && x.BookedAtUtc <= DateTime.UtcNow.AddMinutes(5), "Enter when the booking was made.");
                Guard.That(!await db.FertilizerBookings.AnyAsync(b => b.ShopId == x.ShopId && b.BookingRef == x.BookingRef), "This booking ID is already recorded.");
                if (x.ExpiresAtUtc == default)
                {
                    var date = IndiaTime.Today(x.BookedAtUtc);
                    var settings = await db.Settings.AsNoTracking().Where(s => s.Key == "Booking.ValidityHours" && (s.ShopId == null || s.ShopId == x.ShopId)).ToListAsync();
                    var setting = EffectiveDated.On(settings, date, s => s.EffectiveFrom);
                    Guard.That(setting is not null, "Set the booking validity in Rule settings.");
                    x.ExpiresAtUtc = x.BookedAtUtc.AddHours(int.Parse(setting!.Value));
                }
                Guard.That(x.ExpiresAtUtc > x.BookedAtUtc, "The expiry must be after the booking time.");
            } },
    };
}
