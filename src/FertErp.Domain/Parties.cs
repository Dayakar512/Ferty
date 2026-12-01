namespace FertErp.Domain;

/// <summary>No Aadhaar number or biometric is ever stored.</summary>
public class Farmer : Entity
{
    public string Name { get; set; } = "";
    [Len(15)] public string Mobile { get; set; } = "";
    public string Village { get; set; } = "";
    [Len(40)] public string? PassbookNumber { get; set; }
    [Quantity] public decimal LandAcres { get; set; }
    public decimal CreditLimit { get; set; }
    public string? GuarantorName { get; set; }
    [Len(15)] public string? GuarantorMobile { get; set; }
    public bool IsActive { get; set; } = true;
    public long LockCounter { get; set; }
}
public class FarmerCrop : Entity
{
    public int FarmerId { get; set; }
    [Len(60)] public string Crop { get; set; } = "";
    public Season Season { get; set; }
    [Quantity] public decimal Acres { get; set; }
}
public class Consent : Entity
{
    public int FarmerId { get; set; }
    public MessageChannel Channel { get; set; }
    public bool Granted { get; set; }
    public DateTime AtUtc { get; set; }
    public int RecordedByUserId { get; set; }
}
public class Supplier : Entity
{
    public string Name { get; set; } = "";
    [Len(15)] public string? Gstin { get; set; }
    [Len(5)] public string StateCode { get; set; } = "TS";
    [Len(15)] public string? Mobile { get; set; }
    public string? LicenceNumber { get; set; }
    public string? SourceCertificateNumber { get; set; }
    public int PaymentTermDays { get; set; }
    public string? BankReference { get; set; }
    public bool IsActive { get; set; } = true;
}
