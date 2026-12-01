using FertErp.Application;
using FertErp.Domain;
using FertErp.Infrastructure;
using FertErp.Web.Infra;
using Microsoft.AspNetCore.Mvc;

namespace FertErp.Web.Controllers;

public record MasterColumn(Field Field, Dictionary<string, string>? Lookup);
public record MasterListModel(MasterDefinition Definition, List<MasterColumn> Columns, List<Entity> Rows, string? Search, bool CanEdit);
public record MasterEditField(Field Field, FieldKind Kind, string Value, List<Option> Options, bool ReadOnly);
public record MasterEditModel(MasterDefinition Definition, int Id, List<MasterEditField> Fields);

public class MastersController(FertDbContext db, WebCurrentUser user, FileStore files) : Controller
{
    private MasterDefinition Find(string key, bool forEdit)
    {
        var definition = Masters.All.FirstOrDefault(m => m.Key == key) ?? throw new RuleException("Unknown screen.");
        user.Require(forEdit ? definition.EditPermission : definition.ViewPermission);
        return definition;
    }

    private async Task<List<Option>> OptionsFor(MasterDefinition definition, Field field)
    {
        if (field.Options is not null) return await field.Options(db, user);
        var type = definition.EntityType.GetProperty(field.Name)!.PropertyType;
        type = Nullable.GetUnderlyingType(type) ?? type;
        return type.IsEnum ? Enum.GetNames(type).Select(n => new Option(n, n)).ToList() : new();
    }

    public async Task<IActionResult> List(string id, string? q)
    {
        var definition = Find(id, false);
        var columns = new List<MasterColumn>();
        foreach (var field in definition.Fields.Where(f => f.InList && !f.IsFile))
            columns.Add(new MasterColumn(field, field.Options is null ? null : (await field.Options(db, user)).ToDictionary(o => o.Value, o => o.Text)));
        return View(new MasterListModel(definition, columns, await definition.ListAsync(db, user, q), q, user.Has(definition.EditPermission)));
    }

    [HttpGet]
    public async Task<IActionResult> Edit(string id, int record = 0)
    {
        var definition = Find(id, true);
        Guard.That(record == 0 || definition.AllowEdit, "This history cannot be edited. Add a new row.");
        var entity = record == 0 ? definition.Create() : await definition.FindAsync(db, user, record);
        if (entity is null) return NotFound();
        var fields = new List<MasterEditField>();
        foreach (var field in definition.Fields)
        {
            var property = definition.EntityType.GetProperty(field.Name)!;
            var value = property.GetValue(entity);
            if (record == 0 && value is DateOnly d && d == default) value = null;
            if (record == 0 && value is int n && n == 0) value = null;
            fields.Add(new MasterEditField(field, FieldBinder.Kind(field, property), FieldBinder.Format(value),
                await OptionsFor(definition, field), field.EditPermission is not null && !user.Has(field.EditPermission)));
        }
        return View(new MasterEditModel(definition, record, fields));
    }

    [HttpPost]
    public async Task<IActionResult> Edit(string id, int record, IFormCollection form)
    {
        var definition = Find(id, true);
        Guard.That(record == 0 || definition.AllowEdit, "This history cannot be edited. Add a new row.");
        var entity = record == 0 ? definition.Create() : await definition.FindAsync(db, user, record);
        if (entity is null) return NotFound();
        foreach (var field in definition.Fields)
        {
            if (field.EditPermission is not null && !user.Has(field.EditPermission)) continue;
            if (field.IsFile)
            {
                var upload = form.Files.GetFile(field.Name);
                if (upload is not null) FieldBinder.Set(entity, field, await files.SaveAsync(upload));
                continue;
            }
            var raw = form[field.Name].ToString();
            FieldBinder.Set(entity, field, raw);
            // A drop-down value must be one of the offered rows, which also keeps other shops' rows out.
            if (field.Options is not null && raw.Length > 0)
                Guard.That((await field.Options(db, user)).Any(o => o.Value == raw), $"{field.Title} is not valid.");
        }
        await definition.SaveAsync(db, user, entity, record == 0);
        TempData["Message"] = "Saved.";
        return RedirectToAction(nameof(List), new { id });
    }

    /// <summary>Downloads a scan only through a record the user is allowed to see.</summary>
    public async Task<IActionResult> Scan(string id, int record, string field)
    {
        var definition = Find(id, false);
        Guard.That(definition.Fields.Any(f => f.IsFile && f.Name == field), "No such file.");
        var entity = await definition.FindAsync(db, user, record);
        var name = entity is null ? null : definition.EntityType.GetProperty(field)!.GetValue(entity) as string;
        var found = name is null ? null : files.Find(name);
        return found is null ? NotFound() : PhysicalFile(found.Value.Path, found.Value.ContentType);
    }
}
