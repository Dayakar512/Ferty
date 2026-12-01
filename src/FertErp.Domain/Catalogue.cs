namespace FertErp.Domain;

public class Manufacturer : Entity { public string Name { get; set; } = ""; }

public class Product : Entity
{
    [Len(40)] public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string? NameTelugu { get; set; }
    public CategoryType Category { get; set; }
    public int ManufacturerId { get; set; }
    public string? TechnicalName { get; set; }
    [Len(60)] public string? Grade { get; set; }
    [Quantity] public decimal PackSize { get; set; } = 1;
    [Len(20)] public string PackUnit { get; set; } = "kg";
    /// <summary>The unit stock is kept in, for example bag or packet.</summary>
    [Len(20)] public string BaseUnit { get; set; } = "bag";
    [Len(10)] public string HsnCode { get; set; } = "";
    [Len(60)] public string? Barcode { get; set; }
    public bool IsSubsidised { get; set; }
    public bool RequiresBooking { get; set; }
    public bool AllowLooseSale { get; set; }
    public bool AllowRepack { get; set; }
    [Quantity] public decimal ReorderLevel { get; set; }
    public bool IsActive { get; set; } = true;
}
public class UnitConversion : Entity
{
    public int ProductId { get; set; }
    [Len(20)] public string UnitName { get; set; } = "";
    /// <summary>How many of this unit make one base unit: 45 for kg in a 45 kg bag, 0.1 for a box of 10 packets.</summary>
    [Quantity] public decimal UnitsPerBase { get; set; } = 1;
}
public class TaxRate : Entity
{
    public int ProductId { get; set; }
    [Len(10)] public string HsnCode { get; set; } = "";
    public decimal RatePercent { get; set; }
    public DateOnly EffectiveFrom { get; set; }
}
/// <summary>Prices per base unit. MRP, notified maximum and selling rate include GST; purchase rate excludes it.</summary>
public class PriceHistory : Entity
{
    public int ProductId { get; set; }
    public decimal Mrp { get; set; }
    public decimal? NotifiedMaxPrice { get; set; }
    public decimal SellingRate { get; set; }
    public decimal PurchaseRate { get; set; }
    public DateOnly EffectiveFrom { get; set; }
}
public class Batch : Entity
{
    public int ProductId { get; set; }
    [Len(60)] public string BatchNo { get; set; } = "";
    public DateOnly? MfgDate { get; set; }
    public DateOnly? ExpiryDate { get; set; }
    /// <summary>MRP printed on this lot, per base unit.</summary>
    public decimal? Mrp { get; set; }
    public int? SupplierId { get; set; }
    public string? SourceReference { get; set; }
}
public class BatchHold : ShopEntity
{
    public int BatchId { get; set; }
    public HoldType Type { get; set; }
    [Len(500)] public string Reason { get; set; } = "";
    public int PlacedByUserId { get; set; }
    public DateTime PlacedAtUtc { get; set; }
    public int? ReleasedByUserId { get; set; }
    public DateTime? ReleasedAtUtc { get; set; }
    [Len(500)] public string? ReleaseNote { get; set; }
}
