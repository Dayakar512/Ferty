using FertErp.Application;
using FertErp.Domain;
using FertErp.Infrastructure;
using FertErp.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;

// Acceptance tests against a real SQL Server. They write test data, so use a NEW EMPTY database
// that has had database/001_schema.sql and 002_constraints.sql run on it. See README.md.
var connection = Environment.GetEnvironmentVariable("FERTERP_TEST_DB");
if (string.IsNullOrWhiteSpace(connection)) { Console.WriteLine("Set FERTERP_TEST_DB to the connection string of a new, empty test database."); return 2; }
var options = new DbContextOptionsBuilder<FertDbContext>().UseSqlServer(connection).Options;
IDbPrimitives primitives = new SqlServerPrimitives();
var clock = new TestClock { UtcNow = new DateTime(2026, 11, 28, 6, 0, 0, DateTimeKind.Utc) };
var owner = new TestUser(1, UserRole.Owner);
var manager = new TestUser(2, UserRole.Manager);
var biller = new TestUser(3, UserRole.BillingOperator);
Ctx As(ICurrentUser u) => new(options, u, clock, primitives);
var passed = 0; var failed = 0;
async Task Test(string name, Func<Task> body)
{
    try { await body(); passed++; Console.WriteLine("  ok   " + name); }
    catch (Exception ex) { failed++; Console.WriteLine($"  FAIL {name}: {ex.Message}\n{ex.StackTrace?.Split('\n').FirstOrDefault()}"); }
}
void Eq<T>(T expected, T actual) { if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception($"expected {expected}, got {actual}"); }
async Task Rejects(Func<Task> a, string contains)
{
    try { await a(); } catch (RuleException ex) { if (!ex.Message.Contains(contains, StringComparison.OrdinalIgnoreCase)) throw new Exception($"wrong rejection: {ex.Message}"); return; }
    throw new Exception("was not rejected: " + contains);
}

var db = As(owner).Db;
// Never run against a database that is in use.
if (await db.Users.AnyAsync()) { Console.WriteLine("This database already has users. Use a new, empty test database. Nothing was changed."); return 2; }
await Seeder.SeedAsync(db, "OwnerPass1234", new DateOnly(2026, 11, 28));
db.Users.AddRange(new User { UserName = "mgr", FullName = "Manager", Role = UserRole.Manager }, new User { UserName = "bill", FullName = "Biller", Role = UserRole.BillingOperator });
await db.SaveChangesAsync();
db.UserShops.AddRange(new UserShop { UserId = 2, ShopId = 1 }, new UserShop { UserId = 3, ShopId = 1 });
await db.SaveChangesAsync();
foreach (var t in new[] { LicenceType.Fertilizer, LicenceType.Seed }) db.Licences.Add(new Licence { ShopId = 1, Type = t, Number = t + "/1", ValidFrom = new(2026, 1, 1), ValidTo = new(2027, 3, 31) });
db.Licences.Add(new Licence { ShopId = 1, Type = LicenceType.Pesticide, Number = "P/1", ValidFrom = new(2025, 1, 1), ValidTo = new(2026, 11, 1) });
await db.SaveChangesAsync();

// ----- Excel import of masters and opening stock -----
byte[] Book(string farmerMobile) => Xlsx.Write(ImportService.Template.Select(t => (t.Sheet, (IReadOnlyList<string>)t.Columns, (IReadOnlyList<object?[]>)(t.Sheet switch
{
    "Suppliers" => new List<object?[]> { new object?[] { "Agro Supplier", "36ABCDE1234F1Z5", "TS", "9000000001", "L1", 30, 1000m } },
    "Farmers" => new List<object?[]> { new object?[] { "Ramesh", farmerMobile, "Kondapur", "PB-1", 5m, 20000m, 500m, "2027-05-31" } },
    "Products" => new List<object?[]> {
        new object?[] { "UREA", "Urea 45kg", "యూరియా", "Fertilizer", "IFFCO", "bag", 45m, "kg", "3102", 5m, "890001", "yes", "yes", "no", 5m, 266.50m, 266.50m, 266.50m, 230m, "2026-01-01" },
        new object?[] { "DAP", "DAP 50kg", "", "Fertilizer", "IFFCO", "bag", 50m, "kg", "3105", 5m, "890002", "no", "no", "yes", 2m, 1350m, 0m, 1350m, 1200m, "2026-01-01" },
        new object?[] { "PEST", "Pesticide 1L", "", "Pesticide", "Bayer", "bottle", 1m, "litre", "3808", 18m, "890003", "no", "no", "no", 1m, 500m, 0m, 480m, 350m, "2026-01-01" },
        new object?[] { "SEED", "Cotton seed", "", "Seed", "Nuziveedu", "packet", 450m, "g", "1209", 0m, "890004", "no", "no", "no", 1m, 900m, 0m, 880m, 700m, "2026-01-01" } },
    _ => new List<object?[]> { new object?[] { "DAP", "d1", "", "2027-12-31", "Main godown", 20m, 1200m, 0m }, new object?[] { "PEST", "p1", "", "2027-06-30", "Main godown", 5m, 350m, 0m },
        new object?[] { "SEED", "old", "", "2026-11-27", "Main godown", 3m, 700m, 0m } }
}))).ToList());

await Test("Import with a bad row saves nothing", async () =>
{
    var r = await new ImportService(As(owner).Posting).ImportAsync(1, new MemoryStream(Book("123")), false);
    Eq(false, r.Saved); Eq(true, r.Errors.Any(e => e.Contains("Mobile"))); Eq(0, As(owner).Db.Products.Count()); Eq(0, As(owner).Db.Suppliers.Count());
});
await Test("Import check-only saves nothing", async () => { var r = await new ImportService(As(owner).Posting).ImportAsync(1, new MemoryStream(Book("9876543210")), true); Eq(0, r.Errors.Count); Eq(0, As(owner).Db.Farmers.Count()); });
await Test("Valid import saves masters, stock and balances", async () =>
{
    var r = await new ImportService(As(owner).Posting).ImportAsync(1, new MemoryStream(Book("9876543210")), false);
    if (!r.Saved) throw new Exception(string.Join("; ", r.Errors));
    Eq(4, As(owner).Db.Products.Count()); Eq(500m, await As(owner).Posting.FarmerBalanceAsync(Farm()));
});

int Sup() => As(owner).Db.Suppliers.First().Id;
int Farm() => As(owner).Db.Farmers.First().Id;
int P(string code) => As(owner).Db.Products.First(x => x.Code == code).Id;
int B(string no) => As(owner).Db.Batches.First(x => x.BatchNo == no).Id;
decimal Stock(string no, int godown = 1) { var batchId = B(no); return As(owner).Db.StockBalances.Where(s => s.BatchId == batchId && s.GodownId == godown).Sum(s => s.Quantity); }

await Test("Purchase with free quantity and freight sets landed cost", async () =>
{
    var r = await new PurchaseService(As(owner).Posting).PostAsync(new PurchaseRequest { ShopId = 1, IdempotencyKey = "pur-1", GodownId = 1, SupplierId = Sup(), SupplierInvoiceNo = "S-100", InvoiceDate = new(2026, 11, 27),
        Freight = 500, Lines = { new PurchaseLineInput { ProductId = P("UREA"), BatchNo = "u1", Quantity = 100, FreeQuantity = 2, Rate = 230 } } });
    var line = As(owner).Db.PurchaseInvoiceLines.First();
    Eq(102m, Stock("U1")); Eq(Rounding.Qty((23000m + 500m) / 102m), line.LandedUnitCost); Eq(23000m + 1150m + 500m, As(owner).Db.PurchaseInvoices.First(i => i.Id == r.DocumentId).TotalAmount);
});
await Test("The same supplier invoice cannot be entered twice", () => Rejects(() => new PurchaseService(As(owner).Posting).PostAsync(new PurchaseRequest { ShopId = 1, IdempotencyKey = "pur-2", GodownId = 1, SupplierId = Sup(), SupplierInvoiceNo = "S-100", InvoiceDate = new(2026, 11, 27), Lines = { new PurchaseLineInput { ProductId = P("UREA"), BatchNo = "u1", Quantity = 1, Rate = 230 } } }), "already entered"));
await Test("A lapsed licence blocks purchase of its category", () => Rejects(() => new PurchaseService(As(owner).Posting).PostAsync(new PurchaseRequest { ShopId = 1, IdempotencyKey = "pur-3", GodownId = 1, SupplierId = Sup(), SupplierInvoiceNo = "S-101", InvoiceDate = new(2026, 11, 27), Lines = { new PurchaseLineInput { ProductId = P("PEST"), BatchNo = "p2", ExpiryDate = new(2027, 1, 1), Quantity = 1, Rate = 300 } } }), "licence"));

SaleRequest Sale(string key, string code, string batch, decimal qty, decimal price, PaymentMode mode = PaymentMode.Cash, int? farmer = null, decimal discount = 0)
{
    var r = new SaleRequest { ShopId = 1, IdempotencyKey = key, FarmerId = farmer, Lines = { new SaleLineInput { ProductId = P(code), BatchId = B(batch), GodownId = 1, Quantity = qty, UnitPrice = price, Discount = discount } } };
    r.Payments.Add(new PaymentInput { Mode = mode, Amount = Rounding.Money(qty * price) - discount });
    return r;
}
SalesService Sales(ICurrentUser u) => new(As(u).Posting);
ApprovalService Approvals(ICurrentUser u) { var posting = As(u).Posting; return new ApprovalService(posting, new SalesService(posting)); }

var first = 0;
await Test("Cash sale posts once; a repeated submit returns the same bill", async () =>
{
    var a = await Sales(biller).PostAsync(Sale("s1", "DAP", "D1", 2, 1350));
    var b = await Sales(biller).PostAsync(Sale("s1", "DAP", "D1", 2, 1350));
    first = a.DocumentId; Eq(a.DocumentNo, b.DocumentNo); Eq(true, b.AlreadyPosted); Eq(1, As(owner).Db.SalesInvoices.Count()); Eq(18m, Stock("D1")); Eq("S1I/26-27/00001", a.DocumentNo);
});
await Test("Above-MRP price is refused", () => Rejects(() => Sales(owner).PostAsync(Sale("s2", "DAP", "D1", 1, 1350.01m)), "above the maximum"));
await Test("Negative stock is refused, leaving no bill and no gap in numbering", async () =>
{
    await Rejects(() => Sales(owner).PostAsync(Sale("s3", "DAP", "D1", 19, 1350)), "Not enough stock");
    Eq(1, As(owner).Db.SalesInvoices.Count()); Eq(18m, Stock("D1")); Eq(2, As(owner).Db.NumberSeries.First(s => s.DocType == "INV").NextNumber);
});
await Test("The last stock can be sold only once (sequential check; run the SQL concurrency test too)", async () =>
{
    var a = await Sales(owner).PostAsync(Sale("last-a", "DAP", "D1", 18, 1350));
    await Rejects(() => Sales(owner).PostAsync(Sale("last-b", "DAP", "D1", 18, 1350)), "Not enough stock");
    await Sales(biller).RequestCancellationAsync(1, a.DocumentId, "test");
    var id = As(owner).Db.ApprovalRequests.OrderByDescending(x => x.Id).First().Id;
    await Approvals(manager).DecideAsync(1, id, true, null);
    Eq(18m, Stock("D1")); Eq(DocStatus.Cancelled, As(owner).Db.SalesInvoices.First(i => i.Id == a.DocumentId).Status);
});
await Test("Expired batch is blocked even for the owner", () => Rejects(() => Sales(owner).PostAsync(Sale("s4", "SEED", "OLD", 1, 880)), "expired"));
await Test("Lapsed licence blocks the sale", () => Rejects(() => Sales(owner).PostAsync(Sale("s5", "PEST", "P1", 1, 480)), "licence"));
await Test("Stop-sale blocks even the owner until released", async () =>
{
    var stock = new StockService(As(owner).Posting);
    await stock.PlaceHoldAsync(1, B("D1"), HoldType.StopSale, "sample failed");
    await Rejects(() => Sales(owner).PostAsync(Sale("s6", "DAP", "D1", 1, 1350)), "blocked");
    Eq(0, (await stock.SellableAsync(1, P("DAP"))).Count);
    await new StockService(As(owner).Posting).ReleaseHoldAsync(1, As(owner).Db.BatchHolds.First().Id, "passed");
    Eq(1, (await new StockService(As(owner).Posting).SellableAsync(1, P("DAP"))).Count);
});
await Test("A user of another shop is refused", () => Rejects(() => Sales(new TestUser(9, UserRole.Owner, 7)).PostAsync(Sale("s7", "DAP", "D1", 1, 1350)), "not assigned"));

// ----- Subsidised sale -----
db.FertilizerBookings.Add(new FertilizerBooking { ShopId = 1, BookingRef = "BK1", FarmerId = Farm(), PassbookNumber = "PB-1", BookedAtUtc = clock.UtcNow.AddHours(-1), ExpiresAtUtc = clock.UtcNow.AddHours(47) });
db.FertilizerBookings.Add(new FertilizerBooking { ShopId = 1, BookingRef = "OLD", FarmerId = Farm(), PassbookNumber = "PB-1", BookedAtUtc = clock.UtcNow.AddHours(-50), ExpiresAtUtc = clock.UtcNow.AddHours(-2) });
db.PurchaseLimitRules.Add(new PurchaseLimitRule { ProductId = P("UREA"), StateCode = "TS", Basis = LimitBasis.BagsPerAcrePerSeason, MaxQuantity = 2, EffectiveFrom = new(2026, 1, 1), Description = "2 bags per acre" });
await db.SaveChangesAsync();
SaleRequest Urea(string key, decimal qty, string? pos, string? booking) { var r = Sale(key, "UREA", "U1", qty, 266.50m, farmer: Farm()); r.PosReference = pos; r.BookingRef = booking; return r; }
await Test("Subsidised sale needs a PoS reference", () => Rejects(() => Sales(biller).PostAsync(Urea("u-a", 2, null, "BK1")), "government PoS"));
await Test("Expired booking is refused", () => Rejects(() => Sales(biller).PostAsync(Urea("u-b", 2, "POS-1", "OLD")), "expired"));
await Test("Purchase limit (5 acres x 2 bags) is enforced", () => Rejects(() => Sales(biller).PostAsync(Urea("u-c", 11, "POS-1", "BK1")), "Purchase limit"));
var ureaBill = 0;
await Test("Subsidised sale posts with PoS pending and the booking used", async () =>
{
    ureaBill = (await Sales(biller).PostAsync(Urea("u-d", 10, "POS-1", "BK1"))).DocumentId;
    var bill = As(owner).Db.SalesInvoices.First(i => i.Id == ureaBill);
    Eq(PosStatus.Pending, bill.PosStatus); Eq((int?)ureaBill, As(owner).Db.FertilizerBookings.First(b => b.BookingRef == "BK1").SalesInvoiceId);
});
await Test("A repeated PoS reference creates no second bill", async () =>
{
    db.FertilizerBookings.Add(new FertilizerBooking { ShopId = 1, BookingRef = "BK2", FarmerId = Farm(), PassbookNumber = "PB-1", BookedAtUtc = clock.UtcNow, ExpiresAtUtc = clock.UtcNow.AddHours(48) });
    await db.SaveChangesAsync();
    var count = As(owner).Db.SalesInvoices.Count();
    await Rejects(() => Sales(biller).PostAsync(Urea("u-e", 1, "POS-1", "BK2")), "already");
    Eq(count, As(owner).Db.SalesInvoices.Count());
});
await Test("PoS file reconciliation sets Mismatch then Matched", async () =>
{
    var ops = new OperationsService(As(manager).Posting);
    var r = await ops.ReconcileAsync(1, new(2026, 11, 1), new(2026, 11, 30), new() { new("POS-1", 9), new("POS-X", 1) });
    Eq(PosStatus.Mismatch, r.Matches.Single().Status); Eq("POS-X", r.OnlyOnPos.Single());
    await ops.ReconcileAsync(1, new(2026, 11, 1), new(2026, 11, 30), new() { new("POS-1", 10) });
    Eq(PosStatus.Matched, As(owner).Db.SalesInvoices.First(i => i.Id == ureaBill).PosStatus);
});

// ----- Credit, discount and approvals -----
await Test("Credit above the limit needs the owner", async () =>
{
    var edit = As(owner).Db; var fid = Farm(); edit.Farmers.First(f => f.Id == fid).CreditLimit = 3000; await edit.SaveChangesAsync();
    var r = Sale("c1", "DAP", "D1", 3, 1350, PaymentMode.Credit, Farm());
    await Rejects(() => Sales(manager).PostAsync(r), "owner must override");
});
await Test("Owner approval is bound to the exact held bill and works once", async () =>
{
    var r = Sale("c2", "DAP", "D1", 3, 1350, PaymentMode.Credit, Farm(), discount: 100);
    var held = await Sales(biller).HoldAsync(r, "Ramesh");
    var approvals = Approvals(biller);
    var id = await approvals.RequestForHeldBillAsync(1, held, ApprovalType.CreditOverride, "harvest due");
    await Rejects(() => Approvals(manager).DecideAsync(1, id, true, null), "Only the owner");
    await Approvals(owner).DecideAsync(1, id, true, "ok");
    var changed = Sale("c3", "DAP", "D1", 4, 1350, PaymentMode.Credit, Farm(), discount: 100); changed.ApprovalId = id;
    await Rejects(() => Sales(biller).PostAsync(changed), "does not match");
    r.ApprovalId = id; r.HeldBillId = held;
    var posted = await Sales(biller).PostAsync(r);
    Eq(0, As(owner).Db.HeldBills.Count()); Eq(500m + 3950m, await As(owner).Posting.FarmerBalanceAsync(Farm()));
    var again = Sale("c4", "DAP", "D1", 3, 1350, PaymentMode.Credit, Farm(), discount: 100); again.ApprovalId = id;
    await Rejects(() => Sales(biller).PostAsync(again), "already used");
});
await Test("Discount above the operator's limit is refused", () => Rejects(() => Sales(biller).PostAsync(Sale("c5", "DAP", "D1", 1, 1350, discount: 50)), "discount"));

var creditBill = As(owner).Db.SalesInvoices.OrderByDescending(i => i.Id).First().Id;
await Test("Receipt settles the oldest due first and keeps the excess as advance", async () =>
{
    await new MoneyService(As(biller).Posting).ReceiveAsync(new ReceiptRequest { ShopId = 1, IdempotencyKey = "r1", FarmerId = Farm(), Amount = 5000 });
    Eq(0, (await As(owner).Posting.OpenItemsAsync(Farm())).Count); Eq(-550m, await As(owner).Posting.FarmerBalanceAsync(Farm()));
});
await Test("An advance settles the next credit bill", async () =>
{
    var posted = await Sales(owner).PostAsync(Sale("c6", "DAP", "D1", 1, 1350, PaymentMode.Credit, Farm()));
    var open = (await As(owner).Posting.OpenItemsAsync(Farm())).Single();
    Eq(800m, open.Open); Eq((int?)posted.DocumentId, open.SalesInvoiceId); creditBill = posted.DocumentId;
});
await Test("A return restores batch, tax and farmer balance", async () =>
{
    var before = Stock("D1");
    var line = As(owner).Db.SalesInvoiceLines.First(l => l.SalesInvoiceId == creditBill);
    var r = await Sales(biller).ReturnAsync(new SalesReturnRequest { ShopId = 1, IdempotencyKey = "ret1", SalesInvoiceId = creditBill, Reason = "unused", RefundMode = PaymentMode.Cash, Lines = { new ReturnLineInput { SourceLineId = line.Id, BaseQuantity = 1 } } });
    var note = As(owner).Db.SalesReturns.First(x => x.Id == r.DocumentId);
    Eq(before + 1, Stock("D1")); Eq(line.Cgst + line.Sgst, note.Cgst + note.Sgst); Eq(800m, note.DueAdjusted); Eq(550m, note.RefundAmount); Eq(-0m, await As(owner).Posting.FarmerBalanceAsync(Farm()));
    await Rejects(() => Sales(biller).ReturnAsync(new SalesReturnRequest { ShopId = 1, IdempotencyKey = "ret2", SalesInvoiceId = creditBill, Reason = "again", Lines = { new ReturnLineInput { SourceLineId = line.Id, BaseQuantity = 1 } } }), "more than");
});
await Test("Unsaleable goods go to quarantine and PoS treatment stays open", async () =>
{
    var line = As(owner).Db.SalesInvoiceLines.First(l => l.SalesInvoiceId == ureaBill);
    var r = await Sales(biller).ReturnAsync(new SalesReturnRequest { ShopId = 1, IdempotencyKey = "ret3", SalesInvoiceId = ureaBill, Reason = "torn", Lines = { new ReturnLineInput { SourceLineId = line.Id, BaseQuantity = 1, Condition = ReturnCondition.Unsaleable } } });
    Eq(1m, Stock("U1", 2)); Eq(PosTreatment.Pending, As(owner).Db.SalesReturns.First(x => x.Id == r.DocumentId).PosTreatment);
    await Sales(manager).RecordPosTreatmentAsync(1, r.DocumentId, true, "reversed on PoS");
});

// ----- Stock approval -----
await Test("The creator cannot approve an adjustment; another user can", async () =>
{
    var id = await new StockService(As(manager).Posting).CreateAdjustmentAsync(1, 1, B("D1"), AdjustmentReason.Damage, -1, "wet bag");
    await Rejects(() => new StockService(As(manager).Posting).DecideAdjustmentAsync(1, id, true), "your own");
    var own = await new StockService(As(owner).Posting).CreateAdjustmentAsync(1, 1, B("D1"), AdjustmentReason.Damage, -1, "torn");
    await Rejects(() => new StockService(As(owner).Posting).DecideAdjustmentAsync(1, own, true), "your own");
    var before = Stock("D1");
    await new StockService(As(owner).Posting).DecideAdjustmentAsync(1, id, true);
    Eq(before - 1, Stock("D1"));
});
await Test("Expired stock moves to quarantine", async () => { await new StockService(As(owner).Posting).QuarantineExpiredAsync(1, "q1"); Eq(0m, Stock("OLD")); Eq(3m, Stock("OLD", 2)); });
await Test("Purchase return removes stock and reduces the payable", async () =>
{
    var line = As(owner).Db.PurchaseInvoiceLines.First();
    var before = Stock("U1");
    await new PurchaseService(As(owner).Posting).ReturnAsync(new PurchaseReturnRequest { ShopId = 1, IdempotencyKey = "pr1", PurchaseInvoiceId = line.PurchaseInvoiceId, GodownId = 1, Reason = "damaged", Lines = { new ReturnLineInput { SourceLineId = line.Id, BaseQuantity = 5 } } });
    Eq(before - 5, Stock("U1")); Eq(5 * 230m * 1.05m, As(owner).Db.PurchaseReturns.First().TotalAmount);
});
await Test("Scheme claim, supplier payment and expense post", async () =>
{
    var s = new PurchaseService(As(owner).Posting);
    var claim = await s.ClaimSchemeAsync(1, "sch1", Sup(), "Rabi rebate", 500);
    await s.SettleSchemeAsync(1, "sch2", claim.DocumentId, true);
    await new MoneyService(As(owner).Posting).PaySupplierAsync(1, "pay1", Sup(), PaymentMode.Bank, 1000, "NEFT");
    await new MoneyService(As(owner).Posting).ExpenseAsync(1, "exp1", "Hamali", PaymentMode.Cash, 200, "unloading");
});

// ----- Consistency -----
var filter = new ReportFilter(1, new(2026, 11, 1), new(2026, 11, 30), SupplierId: null, FarmerId: null);
await Test("All 44 reports run", async () =>
{
    var errors = new List<string>();
    foreach (var info in ReportService.All)
        try { await new ReportService(As(owner).Posting).RunAsync(info.Key, info.Key == "farmer-ledger" ? filter with { FarmerId = Farm() } : info.Key == "supplier-ledger" ? filter with { SupplierId = Sup() } : filter); }
        catch (Exception ex) { errors.Add($"{info.Key}: {ex.Message}"); }
    if (errors.Count > 0) throw new Exception(string.Join("; ", errors));
    Console.WriteLine($"       ({ReportService.All.Length} report definitions)");
});
await Test("Stock balances equal the stock ledger for every godown and batch", () =>
{
    var d = As(owner).Db;
    foreach (var s in d.StockBalances.ToList())
        Eq(d.StockLedger.Where(l => l.GodownId == s.GodownId && l.BatchId == s.BatchId).ToList().Sum(l => l.QuantityIn - l.QuantityOut), s.Quantity);
    return Task.CompletedTask;
});
await Test("Every journal entry balances and the trial balance agrees", async () =>
{
    foreach (var e in As(owner).Db.JournalEntries.Include(x => x.Lines).ToList()) Eq(e.Lines.Sum(l => l.Debit), e.Lines.Sum(l => l.Credit));
    var tb = await new ReportService(As(owner).Posting).RunAsync("trial-balance", filter);
    Eq((decimal)tb.Rows[^1][2]!, (decimal)tb.Rows[^1][3]!);
});
await Test("Sales GST register, HSN summary, GSTR-3B and output GST account agree", async () =>
{
    var reports = new ReportService(As(owner).Posting);
    var register = (await reports.RunAsync("gst-sales", filter)).Rows.Sum(r => (decimal)r[7]! + (decimal)r[8]!);
    var hsn = (await reports.RunAsync("gst-hsn", filter)).Rows.Sum(r => (decimal)r[4]! + (decimal)r[5]!);
    var r3 = (await reports.RunAsync("gstr3b", filter)).Rows;
    var d = As(owner).Db;
    var account = d.Accounts.First(a => a.Code == AccountCodes.OutputGst).Id;
    var ledger = d.JournalLines.Where(l => l.AccountId == account).ToList().Sum(l => l.Credit - l.Debit);
    Eq(ledger, register); Eq(ledger, hsn); Eq(ledger, (decimal)r3[0][2]! + (decimal)r3[0][3]!);
});
await Test("Dashboard and alerts run; alerts are not duplicated", async () =>
{
    var ops = new OperationsService(As(owner).Posting);
    var a = await ops.RaiseAlertsAsync(); var b = await ops.RaiseAlertsAsync();
    if (a == 0) throw new Exception("expected a licence alert"); Eq(0, b);
    await ops.DashboardAsync(1);
});

// <sql-only>
// ----- Checks that need the real database -----
await Test("Two users selling the last bags at the same moment: only one bill is posted", async () =>
{
    var left = Stock("D1");
    var a = Sale("race-a", "DAP", "D1", left, 1350); var b = Sale("race-b", "DAP", "D1", left, 1350);
    var one = Sales(owner); var two = Sales(biller);
    var results = await Task.WhenAll(
        Task.Run(async () => { try { await one.PostAsync(a); return true; } catch (RuleException) { return false; } }),
        Task.Run(async () => { try { await two.PostAsync(b); return true; } catch (RuleException) { return false; } }));
    Eq(1, results.Count(x => x)); Eq(0m, Stock("D1"));
});
await Test("The same request sent twice at once creates one bill", async () =>
{
    await new StockService(As(manager).Posting).CreateAdjustmentAsync(1, 1, B("D1"), AdjustmentReason.CountDifference, 5, "recount");
    var pending = As(owner).Db.StockAdjustments.OrderByDescending(x => x.Id).First().Id;
    await new StockService(As(owner).Posting).DecideAdjustmentAsync(1, pending, true);
    var one = Sales(owner); var two = Sales(owner);
    var r = await Task.WhenAll(Task.Run(() => one.PostAsync(Sale("twice", "DAP", "D1", 1, 1350))), Task.Run(() => two.PostAsync(Sale("twice", "DAP", "D1", 1, 1350))));
    Eq(r[0].DocumentId, r[1].DocumentId); Eq(4m, Stock("D1"));
});
async Task Blocked(string sql)
{
    try { await As(owner).Db.Database.ExecuteSqlRawAsync(sql); }
    catch (Exception ex) when (ex.Message.Contains("append-only") || ex.Message.Contains("posted bill", StringComparison.OrdinalIgnoreCase) || ex.Message.Contains("Posted bills")) { return; }
    throw new Exception("the database allowed: " + sql);
}
await Test("Database triggers refuse to edit or delete posted records", async () =>
{
    await Blocked("DELETE FROM dbo.StockLedger");
    await Blocked("UPDATE dbo.JournalLines SET Debit = Debit");
    await Blocked("DELETE FROM dbo.AuditLogs");
    await Blocked("UPDATE dbo.SalesInvoices SET TotalAmount = TotalAmount + 1");
});
// </sql-only>

// ----- Day close -----
await Test("Day close needs a reason for a difference, then locks posting", async () =>
{
    var money = new MoneyService(As(biller).Posting);
    var f = await money.DayFiguresAsync(1, new(2026, 11, 28));
    var cash = new Dictionary<int, int> { [500] = 1 };
    await Rejects(() => money.SubmitDayCloseAsync(1, "dc1", new(2026, 11, 28), cash, f.ExpectedUpi, f.ExpectedCard, null, new()), "Enter the reason");
    var close = await new MoneyService(As(biller).Posting).SubmitDayCloseAsync(1, "dc2", new(2026, 11, 28), cash, f.ExpectedUpi, f.ExpectedCard, "counted short", new());
    await new MoneyService(As(manager).Posting).DecideDayCloseAsync(1, close.DocumentId, true);
    Eq(500m, (await new MoneyService(As(owner).Posting).DayFiguresAsync(1, new(2026, 11, 28))).ExpectedCash);
    await Rejects(() => Sales(owner).PostAsync(Sale("after-close", "DAP", "D1", 1, 1350)), "closed");
});

// ----- Sign-in -----
await Test("Five wrong passwords lock the account", async () =>
{
    var auth = new AuthService(As(owner).Db, new PlainProtector(), clock);
    for (var i = 0; i < 5; i++) await auth.SignInAsync("owner", "wrong-password", null);
    Eq(true, (await auth.SignInAsync("owner", "OwnerPass1234", null)).User is null);
    clock.UtcNow = clock.UtcNow.AddMinutes(16);
    Eq(true, (await auth.SignInAsync("owner", "OwnerPass1234", null)).User is not null);
});
await Test("Two-step sign-in requires a fresh code", async () =>
{
    var auth = new AuthService(As(owner).Db, new PlainProtector(), clock);
    var secret = await auth.BeginTotpAsync(1);
    var code = Totp.Code(Totp.FromBase32(secret), Totp.Step(clock.UtcNow));
    await auth.EnableTotpAsync(1, code);
    Eq(true, (await auth.SignInAsync("owner", "OwnerPass1234", null)).NeedsCode);
    Eq(true, (await auth.SignInAsync("owner", "OwnerPass1234", code)).User is null);
    clock.UtcNow = clock.UtcNow.AddSeconds(60);
    Eq(true, (await auth.SignInAsync("owner", "OwnerPass1234", Totp.Code(Totp.FromBase32(secret), Totp.Step(clock.UtcNow)))).User is not null);
});

await Test("Admin password reset gives a one-time password, unlocks and forces a change", async () =>
{
    var auth = new AuthService(As(owner).Db, new PlainProtector(), clock);
    await Rejects(() => new AuthService(As(biller).Db, new PlainProtector(), clock).ResetPasswordAsync(biller, 2), "permission");
    await Rejects(() => auth.ResetPasswordAsync(owner, 1), "Change password");
    var first = await auth.ResetPasswordAsync(owner, 3);
    for (var i = 0; i < 5; i++) await auth.SignInAsync("bill", "wrong-password", null);
    Eq(true, (await auth.SignInAsync("bill", first.TempPassword, null)).User is null);   // locked
    var (name, temp) = await auth.ResetPasswordAsync(owner, 3);
    Eq("bill", name); Eq(12, temp.Length);
    Eq(true, (await auth.SignInAsync("bill", first.TempPassword, null)).User is null);   // earlier one no longer works
    var signedIn = (await auth.SignInAsync("bill", temp, null)).User;
    Eq(true, signedIn is not null && signedIn.MustChangePassword);
});

await Test("A trusted browser signs in with only the code, and loses trust when the password changes", async () =>
{
    var auth = new AuthService(As(owner).Db, new PlainProtector(), clock);
    var secret = await auth.BeginTotpAsync(2);                                    // mgr turns on two-step
    await auth.EnableTotpAsync(2, Totp.Code(Totp.FromBase32(secret), Totp.Step(clock.UtcNow)));

    var token = await auth.TrustDeviceAsync(2, "test-agent", TimeSpan.FromDays(30));
    Eq("mgr", await auth.TrustedUserNameAsync(token));

    clock.UtcNow = clock.UtcNow.AddSeconds(60);
    var good = await auth.SignInWithDeviceAsync(token, Totp.Code(Totp.FromBase32(secret), Totp.Step(clock.UtcNow)));
    Eq(true, good.User is not null && good.User!.Id == 2);                        // code only, no password

    var wrong = await auth.SignInWithDeviceAsync(token, "000000");
    Eq(true, wrong.User is null && wrong.NeedsCode);                              // still asks for a code

    var expired = await auth.TrustDeviceAsync(2, "old", TimeSpan.FromSeconds(-1));
    Eq(null, await auth.TrustedUserNameAsync(expired));                           // past its life, not trusted

    await auth.SaveUserAsync(owner, 2, "mgr", "Manager", UserRole.Manager, true, 5m, "MgrPass123456", new[] { 1 }, false);
    Eq(null, await auth.TrustedUserNameAsync(token));                             // a new password drops trusted browsers
    var after = await auth.SignInWithDeviceAsync(token, Totp.Code(Totp.FromBase32(secret), Totp.Step(clock.UtcNow)));
    Eq(true, after.User is null);
});

await Test("The audit log keeps old and new values (FR-37) without secrets", () =>
{
    var rows = As(owner).Db.AuditLogs.ToList();
    var change = rows.First(a => a.EntityName == "Farmer" && a.Action == "Modified");
    Eq(true, change.OldValues!.Contains("20000") && change.NewValues!.Contains("3000"));
    Eq(false, rows.Any(a => (a.NewValues ?? "").Contains("PasswordHash") || (a.NewValues ?? "").Contains("TotpSecret")));
    return Task.CompletedTask;
});

// <report>
Console.WriteLine($"{passed} passed, {failed} failed");
return failed == 0 ? 0 : 1;

class TestClock : IClock { public DateTime UtcNow { get; set; } }
class PlainProtector : ISecretProtector { public string Protect(string s) => s; public string Unprotect(string s) => s; }
class TestUser(int id, UserRole role, int shop = 1) : ICurrentUser
{
    public int UserId => id; public string UserName => role.ToString(); public UserRole Role => role;
    public decimal MaxDiscountPercent => role == UserRole.Manager ? 5 : role == UserRole.Owner ? 100 : 0;
    public IReadOnlyCollection<int> ShopIds => new[] { shop };
    public bool Has(string permission) => Perm.Defaults(role).Contains(permission);
}
class Ctx
{
    public FertDbContext Db; public PostingContext Posting;
    public Ctx(DbContextOptions<FertDbContext> o, ICurrentUser u, IClock c, IDbPrimitives s) { Db = new FertDbContext(o, u); Posting = new PostingContext(Db, s, u, c); }
}
