using FertErp.Domain;
namespace FertErp.Application;

/// <summary>A business rule was broken. The message is safe to show to the user.</summary>
public class RuleException(string message) : Exception(message);

/// <summary>The only place where rounding is defined.</summary>
public static class Rounding
{
    public static decimal Money(decimal v) => Math.Round(v, 2, MidpointRounding.AwayFromZero);
    public static decimal Qty(decimal v) => Math.Round(v, 3, MidpointRounding.AwayFromZero);
}

public static class Guard
{
    public static void That(bool ok, string message) { if (!ok) throw new RuleException(message); }
}

public static class IndiaTime
{
    private static readonly TimeSpan Offset = new(5, 30, 0);
    public static DateTime Local(DateTime utc) => utc + Offset;
    public static DateOnly Today(DateTime utc) => DateOnly.FromDateTime(utc + Offset);
    public static DateTime ToUtc(DateTime local) => DateTime.SpecifyKind(local - Offset, DateTimeKind.Utc);
}

public interface IClock { DateTime UtcNow { get; } }
public sealed class SystemClock : IClock { public DateTime UtcNow => DateTime.UtcNow; }

/// <summary>The signed-in user. Implemented by the web layer from verified claims.</summary>
public interface ICurrentUser
{
    int UserId { get; }
    string UserName { get; }
    UserRole Role { get; }
    decimal MaxDiscountPercent { get; }
    IReadOnlyCollection<int> ShopIds { get; }
    bool Has(string permission);
}

public static class CurrentUserExtensions
{
    public static void Require(this ICurrentUser u, string permission) =>
        Guard.That(u.Has(permission), "You do not have permission for this action.");
    public static void RequireShop(this ICurrentUser u, int shopId) =>
        Guard.That(u.ShopIds.Contains(shopId), "You are not assigned to this shop.");
}
