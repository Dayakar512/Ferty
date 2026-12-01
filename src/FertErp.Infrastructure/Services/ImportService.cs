using System.Globalization;
using FertErp.Application;
using FertErp.Domain;
using Microsoft.EntityFrameworkCore;

namespace FertErp.Infrastructure.Services;

public record ImportResult(bool Saved, List<string> Errors, Dictionary<string, int> Counts);

/// <summary>Excel import of masters, opening stock and balances (FR-38). Any error means nothing is saved.</summary>
public class ImportService(PostingContext p)
{
    private FertDbContext Db => p.Db;

    public static readonly (string Sheet, string[] Columns)[] Template =
    {
        ("Suppliers", new[] { "Name", "Gstin", "StateCode", "Mobile", "LicenceNumber", "PaymentTermDays", "OpeningPayable" }),
        ("Farmers", new[] { "Name", "Mobile", "Village", "PassbookNumber", "LandAcres", "CreditLimit", "OpeningDue", "OpeningDueDate" }),
        ("Products", new[] { "Code", "Name", "NameTelugu", "Category", "Manufacturer", "BaseUnit", "PackSize", "PackUnit", "HsnCode", "GstRate",
            "Barcode", "Subsidised", "RequiresBooking", "LooseSale", "ReorderLevel", "Mrp", "NotifiedMaxPrice", "SellingRate", "PurchaseRate", "EffectiveFrom" }),
        ("OpeningStock", new[] { "ProductCode", "BatchNo", "MfgDate", "ExpiryDate", "Godown", "Quantity", "UnitCost", "BatchMrp" })
    };

    public static byte[] TemplateWorkbook() => Xlsx.Write(Template
        .Select(t => (t.Sheet, (IReadOnlyList<string>)t.Columns, (IReadOnlyList<object?[]>)new List<object?[]>())).ToList());

    public async Task<ImportResult> ImportAsync(int shopId, Stream file, bool dryRun)
    {
        p.User.Require(Perm.Import);
        var book = Xlsx.Read(file);
        var errors = new List<string>();
        var counts = new Dictionary<string, int>();
        List<Dictionary<string, string>> Sheet(string name) => book.GetValueOrDefault(name) ?? new();
        if (Template.All(t => Sheet(t.Sheet).Count == 0)) errors.Add("No data found. Use the downloaded template.");
        if (errors.Count > 0) return new ImportResult(false, errors, counts);

        // A fixed key makes the whole import one transaction; each run gets a new key.
        try
        {
            await p.PostOnceAsync(shopId, $"import-{Guid.NewGuid():N}", "Import", async () =>
            {
                await p.EnsureDayOpenAsync(shopId, p.Today);
                await RunAsync(shopId, Sheet, errors, counts);
                // Throwing rolls everything back for a preview or when any row is wrong.
                if (errors.Count > 0 || dryRun) throw new RollbackImport();
                return (shopId, "IMPORT");
            });
        }
        catch (RollbackImport) { return new ImportResult(false, errors, counts); }
        return new ImportResult(true, errors, counts);
    }
    private sealed class RollbackImport : Exception { }

    private async Task RunAsync(int shopId, Func<string, List<Dictionary<string, string>>> sheet, List<string> errors, Dictionary<string, int> counts)
    {
        async Task EachRow(string name, Func<Row, Task> work)
        {
            var rows = sheet(name);
            for (var i = 0; i < rows.Count; i++)
            {
                try { await work(new Row(rows[i])); counts[name] = counts.GetValueOrDefault(name) + 1; }
                catch (RuleException ex) { errors.Add($"{name} row {i + 2}: {ex.Message}"); }
            }
        }
        var today = p.Today;

        await EachRow("Suppliers", async r =>
        {
            var name = r.Required("Name", 200);
            Guard.That(!await Db.Suppliers.AnyAsync(s => s.Name == name), $"Supplier '{name}' already exists.");
            var supplier = new Supplier
            {
                Name = name, Gstin = r.Optional("Gstin", 15), StateCode = r.Optional("StateCode", 5) ?? "TS", Mobile = r.Optional("Mobile", 15),
                LicenceNumber = r.Optional("LicenceNumber", 200), PaymentTermDays = (int)r.Number("PaymentTermDays")
            };
            var payable = r.MoneyValue("OpeningPayable");
            Db.Suppliers.Add(supplier);
            await Db.SaveChangesAsync();
            if (payable > 0)
                await p.JournalAsync(shopId, today, "Opening", supplier.Id, "OPENING", $"Opening payable {name}",
                    new JournalBuilder().Debit(AccountCodes.OpeningEquity, payable).Credit(AccountCodes.Payable, payable, supplierId: supplier.Id));
        });

        await EachRow("Farmers", async r =>
        {
            var name = r.Required("Name", 200);
            var mobile = r.Required("Mobile", 15);
            var passbook = r.Optional("PassbookNumber", 40);
            Privacy.RejectAadhaar(name, passbook);
            Guard.That(mobile.Length == 10 && mobile.All(char.IsDigit), "Mobile must have 10 digits.");
            Guard.That(!await Db.Farmers.AnyAsync(f => f.Mobile == mobile && f.Name == name), $"Farmer '{name}' already exists.");
            var due = r.MoneyValue("OpeningDue");
            var dueDate = r.Date("OpeningDueDate") ?? SeasonCalendar.DueDate(today);
            var farmer = new Farmer
            {
                Name = name, Mobile = mobile, Village = r.Required("Village", 200), PassbookNumber = passbook,
                LandAcres = r.Quantity("LandAcres"), CreditLimit = r.MoneyValue("CreditLimit")
            };
            Db.Farmers.Add(farmer);
            await Db.SaveChangesAsync();
            if (due > 0)
            {
                var (season, year) = SeasonCalendar.For(dueDate);
                Db.OpeningDues.Add(new OpeningDue { ShopId = shopId, FarmerId = farmer.Id, Amount = due, AsOfDate = today, DueDate = dueDate, Season = season, SeasonYear = year });
                await p.JournalAsync(shopId, today, "Opening", farmer.Id, "OPENING", $"Opening due {name}",
                    new JournalBuilder().Debit(AccountCodes.Receivable, due, farmer.Id).Credit(AccountCodes.OpeningEquity, due));
            }
        });

        await EachRow("Products", async r =>
        {
            var code = r.Required("Code", 40);
            Guard.That(!await Db.Products.AnyAsync(x => x.Code == code), $"Product code '{code}' already exists.");
            var barcode = r.Optional("Barcode", 60);
            Guard.That(barcode is null || !await Db.Products.AnyAsync(x => x.Barcode == barcode), $"Barcode '{barcode}' is already used.");
            Guard.That(Enum.TryParse<CategoryType>(r.Required("Category", 30), true, out var category) && Enum.IsDefined(category),
                "Category must be one of: " + string.Join(", ", Enum.GetNames<CategoryType>()));
            var maker = r.Required("Manufacturer", 200);
            var mrp = r.MoneyValue("Mrp"); var selling = r.MoneyValue("SellingRate");
            var notified = r.MoneyValue("NotifiedMaxPrice");
            Guard.That(mrp > 0 && selling > 0 && selling <= mrp && (notified == 0 || selling <= notified),
                "SellingRate must be above zero and not above MRP or the notified maximum.");
            var gst = r.Number("GstRate");
            Guard.That(gst is >= 0 and <= 40, "GstRate is not valid.");
            var product = new Product
            {
                Code = code, Name = r.Required("Name", 200), NameTelugu = r.Optional("NameTelugu", 200), Category = category,
                BaseUnit = r.Required("BaseUnit", 20), PackSize = r.Quantity("PackSize"), PackUnit = r.Optional("PackUnit", 20) ?? "kg",
                HsnCode = r.Required("HsnCode", 10), Barcode = barcode, IsSubsidised = r.Flag("Subsidised"),
                RequiresBooking = r.Flag("RequiresBooking"), AllowLooseSale = r.Flag("LooseSale"), ReorderLevel = r.Quantity("ReorderLevel")
            };
            var from = r.Date("EffectiveFrom") ?? today;
            var purchase = r.MoneyValue("PurchaseRate");
            var manufacturer = await Db.Manufacturers.FirstOrDefaultAsync(m => m.Name == maker);
            if (manufacturer is null) { Db.Manufacturers.Add(manufacturer = new Manufacturer { Name = maker }); await Db.SaveChangesAsync(); }
            product.ManufacturerId = manufacturer.Id;
            Db.Products.Add(product);
            await Db.SaveChangesAsync();
            Db.TaxRates.Add(new TaxRate { ProductId = product.Id, HsnCode = product.HsnCode, RatePercent = gst, EffectiveFrom = from });
            Db.PriceHistory.Add(new PriceHistory
            {
                ProductId = product.Id, Mrp = mrp, NotifiedMaxPrice = notified == 0 ? null : notified, SellingRate = selling,
                PurchaseRate = purchase, EffectiveFrom = from
            });
            await Db.SaveChangesAsync();
        });

        await EachRow("OpeningStock", async r =>
        {
            var code = r.Required("ProductCode", 40);
            var product = await Db.Products.FirstOrDefaultAsync(x => x.Code == code);
            Guard.That(product is not null, $"Unknown product code '{code}'.");
            var godownName = r.Required("Godown", 200);
            var godown = await Db.Godowns.FirstOrDefaultAsync(g => g.ShopId == shopId && g.Name == godownName);
            Guard.That(godown is not null, $"Unknown godown '{godownName}'.");
            var quantity = r.Quantity("Quantity"); var cost = r.Quantity("UnitCost"); var batchMrp = r.MoneyValue("BatchMrp");
            Guard.That(quantity > 0, "Quantity must be above zero.");
            var batchNo = r.Required("BatchNo", 60).ToUpperInvariant();
            var expiry = r.Date("ExpiryDate"); var mfg = r.Date("MfgDate");
            Guard.That(product!.Category is not (CategoryType.Seed or CategoryType.Pesticide or CategoryType.BioInput) || expiry is not null, "ExpiryDate is required.");
            var batch = await Db.Batches.FirstOrDefaultAsync(b => b.ProductId == product.Id && b.BatchNo == batchNo);
            if (batch is null)
            {
                Db.Batches.Add(batch = new Batch { ProductId = product.Id, BatchNo = batchNo, MfgDate = mfg, ExpiryDate = expiry, Mrp = batchMrp == 0 ? null : batchMrp });
                await Db.SaveChangesAsync();
            }
            else Guard.That(batch.ExpiryDate == expiry, "This batch exists with a different expiry date.");
            Guard.That(!await Db.StockLedger.AnyAsync(l => l.ShopId == shopId && l.GodownId == godown!.Id && l.BatchId == batch.Id && l.Type == MovementType.Opening),
                "Opening stock for this batch and godown is already entered.");
            await p.MoveStockAsync(shopId, godown!.Id, product.Id, batch.Id, quantity, cost, MovementType.Opening, today, "Opening", batch.Id, "OPENING");
            var value = Rounding.Money(quantity * cost);
            await p.JournalAsync(shopId, today, "Opening", batch.Id, "OPENING", $"Opening stock {code} {batchNo}",
                new JournalBuilder().Debit(AccountCodes.Inventory, value).Credit(AccountCodes.OpeningEquity, value));
            await Db.SaveChangesAsync();
        });
    }

    private sealed class Row(Dictionary<string, string> cells)
    {
        public string? Optional(string column, int max)
        {
            var v = cells.GetValueOrDefault(column, "").Trim();
            Guard.That(v.Length <= max, $"{column} is longer than {max} characters.");
            return v.Length == 0 ? null : v;
        }
        public string Required(string column, int max) => Optional(column, max) ?? throw new RuleException($"{column} is required.");
        public decimal Number(string column)
        {
            var v = cells.GetValueOrDefault(column, "").Trim();
            if (v.Length == 0) return 0;
            // Excel may store numbers in exponent form or with binary noise such as 0.30000000000000004.
            Guard.That(decimal.TryParse(v, NumberStyles.Float | NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out var d) && d >= 0 && d < 1_000_000_000_000m,
                $"{column} must be a number of zero or more.");
            return Math.Round(d, 6);
        }
        public decimal MoneyValue(string column) => Rounding.Money(Number(column));
        public decimal Quantity(string column) => Rounding.Qty(Number(column));
        public bool Flag(string column) => cells.GetValueOrDefault(column, "").Trim().ToLowerInvariant() is "yes" or "y" or "true" or "1";
        public DateOnly? Date(string column)
        {
            var v = cells.GetValueOrDefault(column, "").Trim();
            if (v.Length == 0) return null;
            if (DateOnly.TryParseExact(v, new[] { "yyyy-MM-dd", "dd-MM-yyyy", "dd/MM/yyyy" }, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)) return d;
            if (double.TryParse(v, CultureInfo.InvariantCulture, out var serial) && serial is > 20000 and < 80000)
                return DateOnly.FromDateTime(DateTime.FromOADate(serial));
            throw new RuleException($"{column} must be a date such as 2026-11-28.");
        }
    }
}
