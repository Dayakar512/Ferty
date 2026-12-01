using System.Text;
using FertErp.Application;
using FertErp.Domain;

var passed = 0; var failed = 0;
void Test(string name, Action body)
{
    try { body(); passed++; }
    catch (Exception ex) { failed++; Console.WriteLine($"FAIL {name}: {ex.Message}"); }
}
void Eq<T>(T expected, T actual) { if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception($"expected {expected}, got {actual}"); }
void True(bool value) => Eq(true, value);
void Throws<T>(Action a) where T : Exception { try { a(); } catch (T) { return; } throw new Exception($"expected {typeof(T).Name}"); }
DateOnly D(int y, int m, int d) => new(y, m, d);
var today = D(2026, 11, 28);

Test("Money rounds half away from zero", () => { Eq(2.35m, Rounding.Money(2.345m)); Eq(-2.35m, Rounding.Money(-2.345m)); });
Test("Inclusive tax parts always add back to the gross", () =>
{
    foreach (var rate in new[] { 0m, 5m, 12m, 18m })
        for (var paise = 1; paise <= 20000; paise++)
        {
            var gross = paise / 100m;
            var t = TaxCalculator.FromInclusive(gross, rate);
            if (t.Total != gross || Math.Abs(t.Cgst - t.Sgst) > 0.01m) throw new Exception($"{gross} at {rate}");
        }
});
Test("Inclusive 5%", () => { var t = TaxCalculator.FromInclusive(266.50m, 5); Eq(253.81m, t.Taxable); Eq(12.69m, t.Tax); });
Test("Exclusive tax splits by state", () => { Eq(90m, TaxCalculator.FromExclusive(1000, 18, true).Tax / 2); Eq(180m, TaxCalculator.FromExclusive(1000, 18, true).Igst); Eq(90m, TaxCalculator.FromExclusive(1000, 18, false).Cgst); });
Test("Partial returns add up to the original amount", () =>
{
    decimal done = 0, doneQty = 0;
    for (var i = 0; i < 3; i++) { done += TaxCalculator.Share(100m, done, 3, doneQty, 1); doneQty++; }
    Eq(100m, done);
});
Test("Landed charges are fully allocated", () => { var a = LandedCost.Allocate(new[] { 100m, 100m, 100m }, 100m); Eq(100m, a.Sum()); Eq(33.34m, a[2]); });

Licence L(LicenceStatus s, DateOnly to, string? proof = null) => new() { Type = LicenceType.Fertilizer, ValidFrom = D(2025, 1, 1), ValidTo = to, Status = s, RenewalProofPath = proof };
Test("A lapsed licence blocks its category", () => True(!LicenceRules.Permits(new[] { L(LicenceStatus.Active, D(2026, 11, 27)) }, CategoryType.Fertilizer, today)));
Test("A licence is valid on its last day", () => True(LicenceRules.Permits(new[] { L(LicenceStatus.Active, today) }, CategoryType.Fertilizer, today)));
Test("Renewal pending needs proof", () =>
{
    True(!LicenceRules.Permits(new[] { L(LicenceStatus.RenewalPending, D(2026, 1, 1)) }, CategoryType.Fertilizer, today));
    True(LicenceRules.Permits(new[] { L(LicenceStatus.RenewalPending, D(2026, 1, 1), "p.pdf") }, CategoryType.Fertilizer, today));
});
Test("A suspended licence blocks", () => True(!LicenceRules.Permits(new[] { L(LicenceStatus.Suspended, D(2027, 1, 1), "p.pdf") }, CategoryType.Fertilizer, today)));
Test("Licence alert bands", () => { Eq((int?)90, LicenceRules.AlertBucket(today.AddDays(90), today)); Eq((int?)60, LicenceRules.AlertBucket(today.AddDays(60), today)); Eq((int?)30, LicenceRules.AlertBucket(today, today)); Eq((int?)0, LicenceRules.AlertBucket(today.AddDays(-1), today)); Eq((int?)null, LicenceRules.AlertBucket(today.AddDays(91), today)); });

var batch = new Batch { BatchNo = "B1", ExpiryDate = today };
Test("Sellable on the expiry date, blocked the day after", () => { Eq(null, BatchRules.BlockReason(batch, Array.Empty<BatchHold>(), false, today)); True(BatchRules.BlockReason(batch, Array.Empty<BatchHold>(), false, today.AddDays(1)) != null); });
Test("Holds and quarantine block; released holds do not", () =>
{
    True(BatchRules.BlockReason(batch, new[] { new BatchHold { Type = HoldType.StopSale } }, false, today) != null);
    Eq(null, BatchRules.BlockReason(batch, new[] { new BatchHold { ReleasedAtUtc = DateTime.UtcNow } }, false, today));
    True(BatchRules.BlockReason(batch, Array.Empty<BatchHold>(), true, today) != null);
});
Test("First expiry first out, skipping expired stock", () =>
{
    var picks = Fefo.Suggest(new[] { new BatchStock(1, 1, "late", today.AddDays(90), 10), new BatchStock(2, 1, "expired", today.AddDays(-1), 10),
        new BatchStock(3, 1, "none", null, 10), new BatchStock(4, 1, "soon", today.AddDays(5), 4) }, 16, today);
    Eq("4:4,1:10,3:2", string.Join(",", picks.Select(p => $"{p.BatchId}:{p.Quantity:0}")));
});

Test("Ceiling is the lower of lot MRP and notified maximum", () =>
{
    var price = new PriceHistory { Mrp = 300, NotifiedMaxPrice = 266.50m };
    Eq(266.50m, PriceRules.MaxBasePrice(price, null)); Eq(250m, PriceRules.MaxBasePrice(price, 250m));
});
Test("Loose price rounds down so a full pack never exceeds the ceiling", () => { var unit = PriceRules.MaxUnitPrice(266.50m, 45); Eq(5.92m, unit); True(unit * 45 <= 266.50m); });
Test("Unit conversion must be exact", () => { Eq(0.2m, PriceRules.ToBaseQuantity(9, 45, "Urea")); Eq(0.5m, PriceRules.ToBaseQuantity(25, 50, "DAP")); Throws<RuleException>(() => PriceRules.ToBaseQuantity(1, 45, "Urea")); });
Test("Loose sale only where permitted", () => { Throws<RuleException>(() => PriceRules.CheckQuantity(0.5m, 0.5m, false, "x")); PriceRules.CheckQuantity(0.5m, 0.5m, true, "x"); Throws<RuleException>(() => PriceRules.CheckQuantity(0, 0, true, "x")); });
Test("Effective-dated lookup", () =>
{
    var rows = new[] { new TaxRate { RatePercent = 12, EffectiveFrom = D(2024, 1, 1) }, new TaxRate { RatePercent = 5, EffectiveFrom = D(2025, 9, 22) } };
    Eq(12m, EffectiveDated.On(rows, D(2025, 9, 21), r => r.EffectiveFrom)!.RatePercent);
    Eq(5m, EffectiveDated.On(rows, D(2025, 9, 22), r => r.EffectiveFrom)!.RatePercent);
    True(EffectiveDated.On(rows, D(2023, 1, 1), r => r.EffectiveFrom) is null);
});
Test("Seasons and due dates", () =>
{
    Eq((Season.Kharif, 2026), SeasonCalendar.For(D(2026, 6, 1))); Eq((Season.Rabi, 2026), SeasonCalendar.For(today)); Eq((Season.Rabi, 2026), SeasonCalendar.For(D(2027, 3, 1)));
    Eq(D(2026, 12, 31), SeasonCalendar.DueDate(D(2026, 7, 10))); Eq(D(2027, 5, 31), SeasonCalendar.DueDate(today));
});
Test("Purchase limit per acre and per month", () =>
{
    var acre = new PurchaseLimitRule { Basis = LimitBasis.BagsPerAcrePerSeason, MaxQuantity = 2 };
    Eq(7m, PurchaseLimits.Allowed(acre, 3.5m)); Eq((D(2026, 11, 1), D(2027, 5, 31)), PurchaseLimits.Window(acre, today));
    var month = new PurchaseLimitRule { Basis = LimitBasis.BagsPerBuyerPerMonth, MaxQuantity = 50 };
    Eq((D(2026, 11, 1), D(2026, 11, 30)), PurchaseLimits.Window(month, today));
});
Test("Credit limit and overdue", () => { True(CreditRules.Evaluate(1000, 900, 101, false).LimitExceeded); True(!CreditRules.Evaluate(1000, 900, 100, false).NeedsOverride); True(CreditRules.Evaluate(1000, 0, 1, true).NeedsOverride); True(!CreditRules.Evaluate(0, 500, 0, true).NeedsOverride); });
Test("Receipts settle the oldest due first", () => { var a = CreditRules.AllocateOldestFirst(new[] { (1, today, 100m), (2, today.AddDays(-30), 80m) }, 120m); Eq("2:80,1:40", string.Join(",", a.Select(x => $"{x.Key}:{x.Amount:0}"))); });
Test("Unbalanced journal is refused", () => Throws<InvalidOperationException>(() => new JournalBuilder().Debit("1000", 10).Credit("4000", 9.99m).Build()));
Test("Negative amounts change sides", () => { var l = new JournalBuilder().Debit("5300", -1).Debit("1000", 1).Build(); Eq(1m, l[0].Credit); });

Test("Verhoeff check digit", () => { True(Privacy.VerhoeffValid("2363")); True(!Privacy.VerhoeffValid("2364")); });
Test("Aadhaar-shaped numbers are rejected, other numbers pass", () =>
{
    var valid = Enumerable.Range(0, 10).Select(i => "23412341234" + i).Single(Privacy.VerhoeffValid);
    var invalid = Enumerable.Range(0, 10).Select(i => "23412341234" + i).First(n => !Privacy.VerhoeffValid(n));
    Throws<RuleException>(() => Privacy.RejectAadhaar("id " + valid));
    Throws<RuleException>(() => Privacy.RejectAadhaar($"{valid[..4]} {valid[4..8]} {valid[8..]}"));
    Privacy.RejectAadhaar(invalid, "9876543210", null);
});
Test("Mobile masking", () => Eq("******3210", Privacy.MaskMobile("9876543210")));

var rfcKey = Encoding.ASCII.GetBytes("12345678901234567890");
Test("TOTP matches the RFC 6238 vectors", () => { Eq("94287082", Totp.Code(rfcKey, 59 / 30, 8)); Eq("07081804", Totp.Code(rfcKey, 1111111109 / 30, 8)); Eq("69279037", Totp.Code(rfcKey, 2000000000 / 30, 8)); });
Test("A one-time code cannot be reused", () =>
{
    var secret = Totp.Base32(rfcKey); var now = new DateTime(2026, 11, 28, 10, 0, 0, DateTimeKind.Utc);
    var code = Totp.Code(rfcKey, Totp.Step(now));
    var step = Totp.Verify(secret, code, now, 0);
    True(step is not null); True(Totp.Verify(secret, code, now, step!.Value) is null);
});

Test("PoS matching", () =>
{
    var (matches, only) = PosMatching.Match(new[] { new ErpPosRow("A", 1, 2), new ErpPosRow("B", 2, 3), new ErpPosRow("C", 3, 1) },
        new[] { new PosExportRow("a", 2), new PosExportRow("B", 2), new PosExportRow("Z", 1) });
    Eq("Matched,Mismatch,Pending", string.Join(",", matches.Select(m => m.Status))); Eq("Z", only.Single());
});
Test("Approval hash changes with price or credit", () =>
{
    SaleRequest R(decimal price, decimal credit) => new() { ShopId = 1, FarmerId = 2, Lines = { new SaleLineInput { ProductId = 1, BatchId = 1, GodownId = 1, Quantity = 2, UnitPrice = price } }, Payments = { new PaymentInput { Mode = PaymentMode.Credit, Amount = credit } } };
    Eq(R(10, 20).ApprovalHash(), R(10.00m, 20.0m).ApprovalHash()); True(R(10, 20).ApprovalHash() != R(9, 20).ApprovalHash()); True(R(10, 20).ApprovalHash() != R(10, 19).ApprovalHash());
});
Test("Excel round trip, including Telugu and formula-like text", () =>
{
    var bytes = Xlsx.Write(new[] { ("Farmers", (IReadOnlyList<string>)new[] { "Name", "Amount", "Date", "Empty" }, (IReadOnlyList<object?[]>)new[] { new object?[] { "రైతు =1+1 <&>", 12.5m, today, null } }) });
    File.WriteAllBytes(Path.Combine(Path.GetTempPath(), "ferterp-roundtrip.xlsx"), bytes);
    var row = Xlsx.Read(new MemoryStream(bytes))["Farmers"].Single();
    Eq("రైతు =1+1 <&>", row["Name"]); Eq("12.5", row["Amount"]); Eq("2026-11-28", row["Date"]); Eq("", row["Empty"]);
});
Test("Indian date rolls over at 18:30 UTC", () => { Eq(D(2026, 11, 29), IndiaTime.Today(new DateTime(2026, 11, 28, 18, 30, 0, DateTimeKind.Utc))); Eq(today, IndiaTime.Today(new DateTime(2026, 11, 28, 18, 29, 0, DateTimeKind.Utc))); });

Console.WriteLine($"{passed} passed, {failed} failed");
return failed == 0 ? 0 : 1;
