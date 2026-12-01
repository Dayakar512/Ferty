namespace FertErp.Domain;

public abstract class Entity { public int Id { get; set; } }

/// <summary>Rows owned by one shop. The server must check the caller's shop access before reading or writing.</summary>
public abstract class ShopEntity : Entity { public int ShopId { get; set; } }

/// <summary>Marks a column stored as decimal(18,3). Money is decimal(18,2) by default.</summary>
[AttributeUsage(AttributeTargets.Property)] public sealed class QuantityAttribute : Attribute { }

/// <summary>Maximum string length used by the schema (default 200). 0 means nvarchar(max).</summary>
[AttributeUsage(AttributeTargets.Property)] public sealed class LenAttribute(int length) : Attribute { public int Length { get; } = length; }
