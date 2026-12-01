namespace FertErp.Domain;

public class Company : Entity
{
    public string Name { get; set; } = "";
    public string? Gstin { get; set; }
    [Len(500)] public string Address { get; set; } = "";
    public string StateCode { get; set; } = "TS";
    public string? Phone { get; set; }
}
public class Shop : Entity
{
    public int CompanyId { get; set; }
    [Len(20)] public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string? NameTelugu { get; set; }
    [Len(500)] public string Address { get; set; } = "";
    [Len(5)] public string StateCode { get; set; } = "TS";
    public string? Gstin { get; set; }
    /// <summary>Incremented first in every posting transaction so postings of one shop are serialised.</summary>
    public long LockCounter { get; set; }
}
public class Godown : ShopEntity
{
    public string Name { get; set; } = "";
    public bool IsQuarantine { get; set; }
    public bool IsActive { get; set; } = true;
}
public class FinancialYear : Entity
{
    [Len(10)] public string Code { get; set; } = "";
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
    public bool IsClosed { get; set; }
}
public class NumberSeries : ShopEntity
{
    public int FinancialYearId { get; set; }
    [Len(20)] public string DocType { get; set; } = "";
    [Len(20)] public string Prefix { get; set; } = "";
    public int NextNumber { get; set; } = 1;
}
public class Licence : ShopEntity
{
    public LicenceType Type { get; set; }
    public string Number { get; set; } = "";
    public string? Authority { get; set; }
    public DateOnly ValidFrom { get; set; }
    public DateOnly ValidTo { get; set; }
    public LicenceStatus Status { get; set; } = LicenceStatus.Active;
    [Len(500)] public string? ScanPath { get; set; }
    [Len(500)] public string? RenewalProofPath { get; set; }
}
/// <summary>Supplier source certificate (Form O).</summary>
public class SourceCertificate : ShopEntity
{
    public int SupplierId { get; set; }
    public LicenceType Type { get; set; }
    public string Number { get; set; } = "";
    public DateOnly ValidTo { get; set; }
    [Len(500)] public string? ScanPath { get; set; }
}
/// <summary>Effective-dated rule values (BR-10). ShopId null applies to all shops.</summary>
public class Setting : Entity
{
    public int? ShopId { get; set; }
    [Len(100)] public string Key { get; set; } = "";
    [Len(500)] public string Value { get; set; } = "";
    public DateOnly EffectiveFrom { get; set; }
}
public class Notification : ShopEntity
{
    [Len(30)] public string Kind { get; set; } = "";
    [Len(500)] public string Message { get; set; } = "";
    [Len(200)] public string DedupKey { get; set; } = "";
    public DateTime CreatedAtUtc { get; set; }
    public bool IsRead { get; set; }
}
