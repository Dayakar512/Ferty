using FertErp.Application;
using FertErp.Domain;
using FertErp.Infrastructure;
using FertErp.Infrastructure.Services;
using FertErp.Web.Infra;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FertErp.Web.Controllers;

public record UserListModel(List<User> Users, Dictionary<int, string> Shops, ILookup<int, int> Assigned, int CurrentUserId);
public record UserEditModel(User User, List<Shop> Shops, List<int> Assigned);
public record PasswordResetModel(string UserName, string TempPassword);
public record PermissionModel(HashSet<(UserRole, string)> Granted);

public class AdminController(AuthService auth, ImportService import, FertDbContext db, WebCurrentUser user) : Controller
{
    [Can(Perm.UserAdmin)]
    public async Task<IActionResult> Users() => View(new UserListModel(await db.Users.AsNoTracking().OrderBy(u => u.UserName).ToListAsync(),
        await db.Shops.AsNoTracking().ToDictionaryAsync(s => s.Id, s => s.Name),
        (await db.UserShops.AsNoTracking().ToListAsync()).ToLookup(s => s.UserId, s => s.ShopId), user.UserId));

    [HttpGet, Can(Perm.UserAdmin)]
    public async Task<IActionResult> EditUser(int id = 0)
    {
        var target = id == 0 ? new User { Role = UserRole.BillingOperator } : await db.Users.AsNoTracking().FirstAsync(u => u.Id == id);
        return View(new UserEditModel(target, await db.Shops.AsNoTracking().ToListAsync(),
            await db.UserShops.Where(s => s.UserId == id).Select(s => s.ShopId).ToListAsync()));
    }

    [HttpPost, Can(Perm.UserAdmin)]
    public async Task<IActionResult> EditUser(int id, string userName, string fullName, UserRole role, bool isActive, decimal maxDiscountPercent,
        string? newPassword, List<int> shopIds, bool resetTotp, bool forgetDevices)
    {
        await auth.SaveUserAsync(user, id, userName ?? "", fullName ?? "", role, isActive, maxDiscountPercent, newPassword, shopIds, resetTotp, forgetDevices);
        TempData["Message"] = "User saved. Their open sessions have ended.";
        return RedirectToAction(nameof(Users));
    }

    [HttpPost, Can(Perm.UserAdmin)]
    public async Task<IActionResult> ResetPassword(int id)
    {
        var (userName, temp) = await auth.ResetPasswordAsync(user, id);
        // Shown once on this response only: not put in TempData, not cached.
        Response.Headers.CacheControl = "no-store";
        return View(new PasswordResetModel(userName, temp));
    }

    [HttpGet, Can(Perm.UserAdmin)]
    public async Task<IActionResult> Permissions() =>
        View(new PermissionModel((await db.RolePermissions.AsNoTracking().ToListAsync()).Select(r => (r.Role, r.Permission)).ToHashSet()));

    /// <summary>Some limits are fixed by section 3 and cannot be granted from this screen.</summary>
    public static bool Allowed(UserRole role, string permission) => role switch
    {
        UserRole.Auditor => permission is Perm.Dashboard or Perm.MastersView or Perm.StockView or Perm.Reports or Perm.ReportsProfit or Perm.ReportsCost or Perm.ReportsAudit or Perm.Export,
        UserRole.BillingOperator => permission is not (Perm.ReportsCost or Perm.ReportsProfit or Perm.Approve or Perm.CreditOverride or Perm.UserAdmin or Perm.TaxSetup),
        UserRole.Storekeeper => permission is not (Perm.PriceEdit or Perm.StockApprove or Perm.Approve or Perm.CreditOverride or Perm.UserAdmin or Perm.TaxSetup),
        UserRole.Accountant => permission is not (Perm.StockAdjust or Perm.StockApprove or Perm.Purchase or Perm.PurchaseReturn or Perm.CreditOverride or Perm.UserAdmin),
        UserRole.Manager => permission is not (Perm.UserAdmin or Perm.TaxSetup or Perm.CreditOverride),
        _ => false
    };

    [HttpPost, Can(Perm.UserAdmin)]
    public async Task<IActionResult> Permissions(List<string> grant)
    {
        var wanted = grant.Select(g => g.Split('|')).Where(g => g.Length == 2 && Enum.TryParse<UserRole>(g[0], out var r) && Allowed(r, g[1]) && Perm.All.Contains(g[1]))
            .Select(g => (Enum.Parse<UserRole>(g[0]), g[1])).ToHashSet();
        var current = await db.RolePermissions.Where(r => r.Role != UserRole.Owner).ToListAsync();
        db.RolePermissions.RemoveRange(current.Where(c => !wanted.Contains((c.Role, c.Permission))));
        db.RolePermissions.AddRange(wanted.Where(w => current.All(c => c.Role != w.Item1 || c.Permission != w.Item2))
            .Select(w => new RolePermission { Role = w.Item1, Permission = w.Item2 }));
        await db.SaveChangesAsync();
        TempData["Message"] = "Permissions saved.";
        return RedirectToAction(nameof(Permissions));
    }

    [HttpGet, Can(Perm.Import)]
    public IActionResult Import() => View((ImportResult?)null);

    [Can(Perm.Import)]
    public IActionResult ImportTemplate() => File(ImportService.TemplateWorkbook(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "ferterp-import-template.xlsx");

    [HttpPost, Can(Perm.Import)]
    public async Task<IActionResult> Import(IFormFile? file, bool dryRun)
    {
        Guard.That(file is { Length: > 0 and < 5_000_000 } && file.FileName.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase), "Choose an .xlsx file under 5 MB.");
        using var copy = new MemoryStream();
        await file!.CopyToAsync(copy);
        copy.Position = 0;
        ViewBag.DryRun = dryRun;
        try { return View(await import.ImportAsync(user.ActiveShop.Id, copy, dryRun)); }
        catch (InvalidDataException) { throw new RuleException("The file could not be read as an Excel workbook."); }
    }
}
