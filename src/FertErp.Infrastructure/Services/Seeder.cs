using FertErp.Application;
using FertErp.Domain;
using Microsoft.EntityFrameworkCore;

namespace FertErp.Infrastructure.Services;

public static class Seeder
{
    /// <summary>Creates the first company, shop and owner. Safe to run on every start.</summary>
    public static async Task SeedAsync(FertDbContext db, string? ownerPassword, DateOnly today)
    {
        if (!await db.Accounts.AnyAsync())
            db.Accounts.AddRange(AccountCodes.Chart.Select(a => new Account { Code = a.Code, Name = a.Name, Type = a.Type }));
        if (!await db.RolePermissions.AnyAsync())
            db.RolePermissions.AddRange(Enum.GetValues<UserRole>()
                .SelectMany(r => Perm.Defaults(r).Select(x => new RolePermission { Role = r, Permission = x })));
        if (!await db.FinancialYears.AnyAsync())
        {
            var start = today.Month >= 4 ? today.Year : today.Year - 1;
            db.FinancialYears.Add(new FinancialYear { Code = $"{start}-{(start + 1) % 100:00}", StartDate = new DateOnly(start, 4, 1), EndDate = new DateOnly(start + 1, 3, 31) });
        }
        if (!await db.Settings.AnyAsync())
            db.Settings.Add(new Setting { Key = "Booking.ValidityHours", Value = "48", EffectiveFrom = new DateOnly(2026, 1, 1) });
        await db.SaveChangesAsync();
        if (await db.Users.AnyAsync()) return;

        Guard.That(!string.IsNullOrEmpty(ownerPassword), "Set Seed:OwnerPassword (user secrets or environment variable) for the first run.");
        var company = new Company { Name = "My Fertilizer Business", StateCode = "TS", Address = "Update in Setup" };
        db.Companies.Add(company);
        await db.SaveChangesAsync();
        var shop = new Shop { CompanyId = company.Id, Code = "S1", Name = "Main Shop", StateCode = "TS", Address = "Update in Setup" };
        db.Shops.Add(shop);
        await db.SaveChangesAsync();
        db.Godowns.AddRange(new Godown { ShopId = shop.Id, Name = "Main godown" },
                            new Godown { ShopId = shop.Id, Name = "Quarantine", IsQuarantine = true });
        var owner = new User { UserName = "owner", FullName = "Owner", Role = UserRole.Owner, MustChangePassword = true, MaxDiscountPercent = 100 };
        owner.PasswordHash = AuthService.Hash(owner, ownerPassword!);
        db.Users.Add(owner);
        await db.SaveChangesAsync();
        db.UserShops.Add(new UserShop { UserId = owner.Id, ShopId = shop.Id });
        await db.SaveChangesAsync();
    }
}
