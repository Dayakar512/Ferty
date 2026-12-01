using System.Globalization;
using System.Reflection;
using FertErp.Application;
using FertErp.Domain;
using FertErp.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace FertErp.Web.Infra;

public record Option(string Value, string Text);
public enum FieldKind { Text, Number, Date, DateTime, Check, Select, File }

public class Field
{
    public required string Name { get; init; }
    public string? Label { get; init; }
    public bool Required { get; init; }
    /// <summary>Source of a drop-down. Enum fields get one automatically.</summary>
    public Func<FertDbContext, WebCurrentUser, Task<List<Option>>>? Options { get; init; }
    public bool IsFile { get; init; }
    /// <summary>Only users with this permission can change the field.</summary>
    public string? EditPermission { get; init; }
    public bool InList { get; init; } = true;
    public string Title => Label ?? System.Text.RegularExpressions.Regex.Replace(Name, "(?<=[a-z])(?=[A-Z])", " ");
}

/// <summary>Describes one master screen. Only listed fields are ever bound from the request.</summary>
public abstract class MasterDefinition
{
    public required string Key { get; init; }
    public required string Title { get; init; }
    public required string Group { get; init; }
    public string ViewPermission { get; init; } = Perm.MastersView;
    public required string EditPermission { get; init; }
    public bool AllowEdit { get; init; } = true;
    public string? Note { get; init; }
    public required List<Field> Fields { get; init; }
    public abstract Type EntityType { get; }
    public abstract Task<List<Entity>> ListAsync(FertDbContext db, WebCurrentUser user, string? search);
    public abstract Task<Entity?> FindAsync(FertDbContext db, WebCurrentUser user, int id);
    public abstract Entity Create();
    public abstract Task SaveAsync(FertDbContext db, WebCurrentUser user, Entity entity, bool isNew);
}

public class Master<T> : MasterDefinition where T : Entity, new()
{
    public Func<IQueryable<T>, string, IQueryable<T>>? Search { get; init; }
    public Func<FertDbContext, T, bool, Task>? Validate { get; init; }
    public Func<FertDbContext, WebCurrentUser, T, bool, Task>? AfterSave { get; init; }
    public override Type EntityType => typeof(T);
    public override Entity Create() => new T();

    private static bool Visible(Entity e, WebCurrentUser user) => e is not ShopEntity s || user.ShopIds.Contains(s.ShopId);

    public override async Task<List<Entity>> ListAsync(FertDbContext db, WebCurrentUser user, string? search)
    {
        IQueryable<T> query = db.Set<T>().AsNoTracking();
        if (Search is not null && !string.IsNullOrWhiteSpace(search)) query = Search(query, search.Trim());
        var rows = await query.OrderByDescending(x => x.Id).Take(500).ToListAsync();
        // Shop-owned rows are limited to the selected shop.
        return rows.Where(r => r is not ShopEntity s || s.ShopId == user.ActiveShop.Id).Cast<Entity>().ToList();
    }
    public override async Task<Entity?> FindAsync(FertDbContext db, WebCurrentUser user, int id)
    {
        var entity = await db.Set<T>().FirstOrDefaultAsync(x => x.Id == id);
        return entity is not null && Visible(entity, user) ? entity : null;
    }
    public override async Task SaveAsync(FertDbContext db, WebCurrentUser user, Entity entity, bool isNew)
    {
        var typed = (T)entity;
        if (isNew && typed is ShopEntity shopOwned) shopOwned.ShopId = user.ActiveShop.Id;
        if (Validate is not null) await Validate(db, typed, isNew);
        if (isNew) db.Set<T>().Add(typed);
        await db.SaveChangesAsync();
        if (AfterSave is not null) await AfterSave(db, user, typed, isNew);
    }
}

public static class FieldBinder
{
    public static FieldKind Kind(Field field, PropertyInfo p)
    {
        var t = Nullable.GetUnderlyingType(p.PropertyType) ?? p.PropertyType;
        return field.IsFile ? FieldKind.File : field.Options is not null || t.IsEnum ? FieldKind.Select
            : t == typeof(bool) ? FieldKind.Check : t == typeof(DateOnly) ? FieldKind.Date : t == typeof(DateTime) ? FieldKind.DateTime
            : t == typeof(int) || t == typeof(decimal) ? FieldKind.Number : FieldKind.Text;
    }

    /// <summary>Value as an HTML input expects it. Date-times are shown in Indian time.</summary>
    public static string Format(object? value) => value switch
    {
        null => "",
        DateOnly d => d.ToString("yyyy-MM-dd"),
        DateTime d => d == default ? "" : IndiaTime.Local(d).ToString("yyyy-MM-ddTHH:mm"),
        Enum e => e.ToString(),
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString()!
    };

    public static void Set(Entity entity, Field field, string? raw)
    {
        var p = entity.GetType().GetProperty(field.Name)!;
        var t = Nullable.GetUnderlyingType(p.PropertyType) ?? p.PropertyType;
        var nullable = Nullable.GetUnderlyingType(p.PropertyType) is not null ||
            (t == typeof(string) && new NullabilityInfoContext().Create(p).WriteState == NullabilityState.Nullable);
        var text = raw?.Trim() ?? "";
        if (t == typeof(bool)) { p.SetValue(entity, text.StartsWith("true", StringComparison.OrdinalIgnoreCase)); return; }
        if (text.Length == 0)
        {
            Guard.That(!field.Required, $"{field.Title} is required.");
            if (nullable) p.SetValue(entity, null);
            else if (t == typeof(string)) p.SetValue(entity, "");
            else if (t == typeof(decimal)) p.SetValue(entity, 0m);
            else if (t == typeof(int) && field.Options is null) p.SetValue(entity, 0);
            else if (t != typeof(DateTime)) throw new RuleException($"{field.Title} is required.");
            return;
        }
        try
        {
            object value;
            if (t == typeof(string))
            {
                var max = p.GetCustomAttribute<LenAttribute>()?.Length ?? 200;
                Guard.That(max == 0 || text.Length <= max, $"{field.Title} is longer than {max} characters.");
                value = text;
            }
            else if (t.IsEnum)
            {
                value = Enum.Parse(t, text, true);
                Guard.That(Enum.IsDefined(t, value), $"{field.Title} is not valid.");
            }
            else if (t == typeof(int)) value = int.Parse(text, CultureInfo.InvariantCulture);
            else if (t == typeof(decimal))
            {
                var number = decimal.Parse(text, NumberStyles.Number, CultureInfo.InvariantCulture);
                Guard.That(number >= 0, $"{field.Title} cannot be negative.");
                value = p.GetCustomAttribute<QuantityAttribute>() is null ? Rounding.Money(number) : Rounding.Qty(number);
            }
            else if (t == typeof(DateOnly)) value = DateOnly.ParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture);
            else if (t == typeof(DateTime)) value = IndiaTime.ToUtc(DateTime.Parse(text, CultureInfo.InvariantCulture));
            else throw new RuleException($"{field.Title} cannot be edited.");
            p.SetValue(entity, value);
        }
        catch (Exception ex) when (ex is FormatException or OverflowException or ArgumentException)
        {
            throw new RuleException($"{field.Title} is not valid.");
        }
    }
}
