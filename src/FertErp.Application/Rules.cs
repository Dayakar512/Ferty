using FertErp.Domain;
namespace FertErp.Application;

public record TaxSplit(decimal Taxable, decimal Cgst, decimal Sgst, decimal Igst)
{
    public decimal Tax => Cgst + Sgst + Igst;
    public decimal Total => Taxable + Tax;
}

public static class TaxCalculator
{
    /// <summary>For tax-inclusive retail prices. Taxable plus tax always equals the gross amount.</summary>
    public static TaxSplit FromInclusive(decimal gross, decimal rate)
    {
        var taxable = Rounding.Money(gross * 100m / (100m + rate));
        var tax = gross - taxable;
        var cgst = Rounding.Money(tax / 2m);
        return new TaxSplit(taxable, cgst, tax - cgst, 0);
    }
    public static TaxSplit FromExclusive(decimal taxable, decimal rate, bool interState)
    {
        var tax = Rounding.Money(taxable * rate / 100m);
        if (interState) return new TaxSplit(taxable, 0, 0, tax);
        var cgst = Rounding.Money(tax / 2m);
        return new TaxSplit(taxable, cgst, tax - cgst, 0);
    }
    /// <summary>The share of an original line being returned. The last return takes the exact remainder.</summary>
    public static decimal Share(decimal originalAmount, decimal alreadyReturnedAmount, decimal originalQty, decimal alreadyReturnedQty, decimal qty) =>
        qty + alreadyReturnedQty >= originalQty
            ? originalAmount - alreadyReturnedAmount
            : Rounding.Money(originalAmount * qty / originalQty);
}

public static class LandedCost
{
    /// <summary>Spreads charges over lines by taxable value. The last line takes the rounding remainder.</summary>
    public static decimal[] Allocate(IReadOnlyList<decimal> lineValues, decimal charges)
    {
        var result = new decimal[lineValues.Count];
        if (lineValues.Count == 0) return result;
        var total = lineValues.Sum();
        decimal used = 0;
        for (var i = 0; i < lineValues.Count - 1; i++)
        {
            result[i] = total == 0 ? Rounding.Money(charges / lineValues.Count) : Rounding.Money(charges * lineValues[i] / total);
            used += result[i];
        }
        result[^1] = charges - used;
        return result;
    }
}

public static class LicenceRules
{
    public static LicenceType? RequiredFor(CategoryType category) => category switch
    {
        CategoryType.Fertilizer => LicenceType.Fertilizer,
        CategoryType.Seed => LicenceType.Seed,
        CategoryType.Pesticide => LicenceType.Pesticide,
        _ => null   // Confirm with the agriculture officer whether micronutrients or bio-inputs need a licence.
    };

    /// <summary>BR-03. Renewal-pending counts only when proof is on file.</summary>
    public static bool Permits(IEnumerable<Licence> licences, CategoryType category, DateOnly date)
    {
        var type = RequiredFor(category);
        if (type is null) return true;
        return licences.Any(l => l.Type == type && l.ValidFrom <= date &&
            ((l.Status == LicenceStatus.Active && l.ValidTo >= date) ||
             (l.Status == LicenceStatus.RenewalPending && !string.IsNullOrWhiteSpace(l.RenewalProofPath))));
    }

    /// <summary>Returns 0 (expired), 30, 60 or 90, or null when no alert is due.</summary>
    public static int? AlertBucket(DateOnly validTo, DateOnly today)
    {
        var days = validTo.DayNumber - today.DayNumber;
        return days < 0 ? 0 : days <= 30 ? 30 : days <= 60 ? 60 : days <= 90 ? 90 : null;
    }
}

public static class BatchRules
{
    public static bool IsExpired(DateOnly? expiry, DateOnly today) => expiry is not null && expiry.Value < today;

    /// <summary>BR-02. No role can override these, so no override parameter exists.</summary>
    public static string? BlockReason(Batch batch, IEnumerable<BatchHold> activeHolds, bool quarantineGodown, DateOnly today)
    {
        if (IsExpired(batch.ExpiryDate, today)) return $"Batch {batch.BatchNo} expired on {batch.ExpiryDate:dd-MM-yyyy}.";
        var hold = activeHolds.FirstOrDefault(h => h.ReleasedAtUtc is null);
        if (hold is not null) return $"Batch {batch.BatchNo} is blocked ({hold.Type}): {hold.Reason}";
        return quarantineGodown ? "Stock in a quarantine godown cannot be sold." : null;
    }
}

public record BatchStock(int BatchId, int GodownId, string BatchNo, DateOnly? ExpiryDate, decimal Available);
public record BatchPick(int BatchId, int GodownId, decimal Quantity);

public static class Fefo
{
    /// <summary>First expiry first out. Expired stock is never suggested; batches without expiry come last.</summary>
    public static List<BatchPick> Suggest(IEnumerable<BatchStock> stock, decimal quantity, DateOnly today)
    {
        var picks = new List<BatchPick>();
        foreach (var s in stock.Where(s => s.Available > 0 && !BatchRules.IsExpired(s.ExpiryDate, today))
                               .OrderBy(s => s.ExpiryDate ?? DateOnly.MaxValue).ThenBy(s => s.BatchId))
        {
            if (quantity <= 0) break;
            var take = Math.Min(quantity, s.Available);
            picks.Add(new BatchPick(s.BatchId, s.GodownId, take));
            quantity -= take;
        }
        return picks;
    }
}

public static class PriceRules
{
    /// <summary>The lowest of the lot MRP (or list MRP) and the notified maximum, per base unit.</summary>
    public static decimal MaxBasePrice(PriceHistory price, decimal? batchMrp)
    {
        var mrp = batchMrp is > 0 ? batchMrp.Value : price.Mrp;
        return price.NotifiedMaxPrice is > 0 ? Math.Min(mrp, price.NotifiedMaxPrice.Value) : mrp;
    }
    /// <summary>Loose-sale ceilings round down so the total can never exceed the pack price (BR-04).</summary>
    public static decimal MaxUnitPrice(decimal maxBasePrice, decimal unitsPerBase) =>
        Math.Floor(maxBasePrice * 100m / unitsPerBase) / 100m;

    /// <summary>Stock holds 3 decimals, so a sale that cannot convert exactly is refused rather than left to drift.</summary>
    public static decimal ToBaseQuantity(decimal quantity, decimal unitsPerBase, string product)
    {
        Guard.That(unitsPerBase > 0, $"{product}: the unit conversion is not valid.");
        var baseQty = Rounding.Qty(quantity / unitsPerBase);
        Guard.That(Math.Abs(baseQty * unitsPerBase - quantity) < 0.000001m,
            $"{product}: {quantity} does not convert exactly to stock units. Repack into a loose (kg or ml) product to sell this quantity.");
        return baseQty;
    }

    public static void CheckQuantity(decimal quantity, decimal baseQuantity, bool allowLoose, string product)
    {
        Guard.That(quantity > 0 && baseQuantity > 0, $"{product}: quantity must be more than zero.");
        Guard.That(Rounding.Qty(quantity) == quantity, $"{product}: use at most 3 decimal places.");
        Guard.That(allowLoose || baseQuantity == Math.Truncate(baseQuantity), $"{product}: loose sale is not permitted.");
    }
}

public static class EffectiveDated
{
    public static T? On<T>(IEnumerable<T> items, DateOnly date, Func<T, DateOnly> from) where T : class =>
        items.Where(i => from(i) <= date).OrderByDescending(from).FirstOrDefault();
}

public static class SeasonCalendar
{
    /// <summary>Kharif is June to October; Rabi is November to May and is named by its starting year.</summary>
    public static (Season Season, int Year) For(DateOnly d) =>
        d.Month is >= 6 and <= 10 ? (Season.Kharif, d.Year) : (Season.Rabi, d.Month >= 11 ? d.Year : d.Year - 1);

    /// <summary>Default harvest due date. Month numbers come from settings.</summary>
    public static DateOnly DueDate(DateOnly billDate, int kharifDueMonth = 12, int rabiDueMonth = 5)
    {
        var month = For(billDate).Season == Season.Kharif ? kharifDueMonth : rabiDueMonth;
        var year = month >= billDate.Month ? billDate.Year : billDate.Year + 1;
        return new DateOnly(year, month, DateTime.DaysInMonth(year, month));
    }
    public static (DateOnly Start, DateOnly End) Range(DateOnly d)
    {
        var (season, year) = For(d);
        return season == Season.Kharif
            ? (new DateOnly(year, 6, 1), new DateOnly(year, 10, 31))
            : (new DateOnly(year, 11, 1), new DateOnly(year + 1, 5, 31));
    }
}

public static class PurchaseLimits
{
    public static decimal Allowed(PurchaseLimitRule rule, decimal landAcres) =>
        rule.Basis == LimitBasis.BagsPerAcrePerSeason ? Rounding.Qty(rule.MaxQuantity * landAcres) : rule.MaxQuantity;

    public static (DateOnly Start, DateOnly End) Window(PurchaseLimitRule rule, DateOnly date) =>
        rule.Basis == LimitBasis.BagsPerBuyerPerMonth
            ? (new DateOnly(date.Year, date.Month, 1), new DateOnly(date.Year, date.Month, DateTime.DaysInMonth(date.Year, date.Month)))
            : SeasonCalendar.Range(date);
}

public record CreditCheck(bool LimitExceeded, bool Overdue)
{
    public bool NeedsOverride => LimitExceeded || Overdue;
    public string Describe(decimal limit, decimal outstanding, decimal newCredit) => string.Join(" ",
        LimitExceeded ? $"Credit limit {limit:N2} exceeded: due {outstanding:N2} plus this bill {newCredit:N2}." : "",
        Overdue ? "The farmer has overdue bills." : "").Trim();
}
public static class CreditRules
{
    public static CreditCheck Evaluate(decimal limit, decimal outstanding, decimal newCredit, bool hasOverdue) =>
        newCredit <= 0 ? new CreditCheck(false, false) : new CreditCheck(outstanding + newCredit > limit, hasOverdue);

    /// <summary>Oldest due first. Returns how much of the amount goes to each open item.</summary>
    public static List<(TKey Key, decimal Amount)> AllocateOldestFirst<TKey>(IEnumerable<(TKey Key, DateOnly Due, decimal Open)> open, decimal amount)
    {
        var result = new List<(TKey, decimal)>();
        foreach (var item in open.Where(o => o.Open > 0).OrderBy(o => o.Due))
        {
            if (amount <= 0) break;
            var use = Math.Min(amount, item.Open);
            result.Add((item.Key, use));
            amount -= use;
        }
        return result;
    }
}
