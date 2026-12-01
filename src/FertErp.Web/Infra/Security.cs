using System.Security.Claims;
using FertErp.Application;
using FertErp.Domain;
using FertErp.Infrastructure;
using FertErp.Infrastructure.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;

namespace FertErp.Web.Infra;

/// <summary>Reloaded from the database on every request, so a disabled user or changed role takes effect at once.</summary>
public record UserState(int UserId, string UserName, string FullName, UserRole Role, decimal MaxDiscountPercent,
    List<Shop> Shops, HashSet<string> Permissions, bool MustChangePassword, bool TotpEnabled);

public sealed class WebCurrentUser(IHttpContextAccessor http) : ICurrentUser
{
    public const string ShopCookie = "ferterp.shop";
    private UserState? State => http.HttpContext?.Items[nameof(UserState)] as UserState;
    public int UserId => State?.UserId ?? 0;
    public string UserName => State?.UserName ?? "system";
    public string FullName => State?.FullName ?? "";
    public UserRole Role => State?.Role ?? 0;
    public decimal MaxDiscountPercent => State?.MaxDiscountPercent ?? 0;
    public IReadOnlyCollection<int> ShopIds => State?.Shops.Select(s => s.Id).ToList() ?? new List<int>();
    public IReadOnlyList<Shop> Shops => State?.Shops ?? new List<Shop>();
    public bool Has(string permission) => State?.Permissions.Contains(permission) == true;

    /// <summary>The selected shop. A tampered cookie falls back to an assigned shop.</summary>
    public Shop ActiveShop
    {
        get
        {
            int.TryParse(http.HttpContext?.Request.Cookies[ShopCookie], out var id);
            return Shops.FirstOrDefault(s => s.Id == id) ?? Shops.FirstOrDefault()
                ?? throw new RuleException("No shop is assigned to you. Ask the owner.");
        }
    }
}

public static class SessionValidator
{
    public static async Task ValidateAsync(CookieValidatePrincipalContext context)
    {
        var db = context.HttpContext.RequestServices.GetRequiredService<FertDbContext>();
        int.TryParse(context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier), out var id);
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == id);
        if (user is null || !user.IsActive || user.SecurityStamp != context.Principal?.FindFirstValue("stamp"))
        {
            context.RejectPrincipal();
            await context.HttpContext.SignOutAsync();
            return;
        }
        var shopIds = await db.UserShops.Where(s => s.UserId == id).Select(s => s.ShopId).ToListAsync();
        var shops = await db.Shops.AsNoTracking().Where(s => shopIds.Contains(s.Id)).OrderBy(s => s.Name).ToListAsync();
        var permissions = user.Role == UserRole.Owner ? Perm.All.ToList()
            : await db.RolePermissions.Where(r => r.Role == user.Role).Select(r => r.Permission).ToListAsync();
        context.HttpContext.Items[nameof(UserState)] = new UserState(user.Id, user.UserName, user.FullName, user.Role,
            user.MaxDiscountPercent, shops, permissions.ToHashSet(), user.MustChangePassword, user.TotpEnabled);
    }

    public static ClaimsPrincipal Principal(User user) => new(new ClaimsIdentity(new[]
    {
        new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()), new Claim(ClaimTypes.Name, user.UserName), new Claim("stamp", user.SecurityStamp)
    }, CookieAuthenticationDefaults.AuthenticationScheme));
}

/// <summary>Server-side permission check on an action or controller.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
public sealed class CanAttribute(string permission) : Attribute, IAuthorizationFilter
{
    public void OnAuthorization(AuthorizationFilterContext context)
    {
        if (!context.HttpContext.RequestServices.GetRequiredService<ICurrentUser>().Has(permission))
            context.Result = new RedirectToActionResult("Denied", "Account", null);
    }
}

public sealed class DataProtectionSecretProtector(IDataProtectionProvider provider) : ISecretProtector
{
    private readonly IDataProtector _protector = provider.CreateProtector("FertErp.Totp");
    public string Protect(string plain) => _protector.Protect(plain);
    public string Unprotect(string cipher) => _protector.Unprotect(cipher);
}
