using System.Security.Cryptography;
using System.Text;
using FertErp.Application;
using FertErp.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace FertErp.Infrastructure.Services;

public interface ISecretProtector { string Protect(string plain); string Unprotect(string cipher); }

public record LoginResult(User? User, string? Error, bool NeedsCode = false);

public class AuthService(FertDbContext db, ISecretProtector protector, IClock clock)
{
    public const int MaxFailures = 5;
    public static readonly TimeSpan LockoutFor = TimeSpan.FromMinutes(15);
    private static readonly PasswordHasher<User> Hasher = new();
    private const string Invalid = "Sign-in failed. Check your details, or wait if the account is locked.";

    public static string Hash(User user, string password)
    {
        Guard.That(password.Length >= 10 && password.Any(char.IsDigit) && password.Any(char.IsLetter),
            "Use at least 10 characters with letters and numbers.");
        return Hasher.HashPassword(user, password);
    }

    public async Task<LoginResult> SignInAsync(string userName, string password, string? code)
    {
        var name = userName.Trim().ToLowerInvariant();
        var user = await db.Users.FirstOrDefaultAsync(u => u.UserName == name);
        if (user is null || !user.IsActive || user.LockoutUntilUtc > clock.UtcNow) return new LoginResult(null, Invalid);
        if (Hasher.VerifyHashedPassword(user, user.PasswordHash, password) == PasswordVerificationResult.Failed)
            return await FailAsync(user);
        if (user.TotpEnabled)
        {
            if (string.IsNullOrWhiteSpace(code)) return new LoginResult(null, "Enter the 6-digit code from your authenticator app.", true);
            var step = Totp.Verify(protector.Unprotect(user.TotpSecretProtected!), code.Trim(), clock.UtcNow, user.LastTotpStep);
            if (step is null) return await FailAsync(user);
            user.LastTotpStep = step.Value;
        }
        user.FailedCount = 0; user.LockoutUntilUtc = null;
        await db.SaveChangesAsync();
        return new LoginResult(user, null);
    }

    private async Task<LoginResult> FailAsync(User user)
    {
        if (++user.FailedCount >= MaxFailures) { user.LockoutUntilUtc = clock.UtcNow + LockoutFor; user.FailedCount = 0; }
        await db.SaveChangesAsync();
        return new LoginResult(null, Invalid);
    }

    public async Task<string> BeginTotpAsync(int userId)
    {
        var user = await db.Users.FirstAsync(u => u.Id == userId);
        Guard.That(!user.TotpEnabled, "Two-step sign-in is already on.");
        if (user.TotpSecretProtected is null)
        {
            user.TotpSecretProtected = protector.Protect(Totp.NewSecret());
            await db.SaveChangesAsync();
        }
        return protector.Unprotect(user.TotpSecretProtected);
    }

    public async Task EnableTotpAsync(int userId, string code)
    {
        var user = await db.Users.FirstAsync(u => u.Id == userId);
        var step = Totp.Verify(protector.Unprotect(user.TotpSecretProtected!), code?.Trim(), clock.UtcNow, user.LastTotpStep);
        Guard.That(step is not null, "That code is not correct.");
        user.TotpEnabled = true; user.LastTotpStep = step!.Value;
        await db.SaveChangesAsync();
    }

    public async Task ChangePasswordAsync(int userId, string current, string next)
    {
        var user = await db.Users.FirstAsync(u => u.Id == userId);
        Guard.That(Hasher.VerifyHashedPassword(user, user.PasswordHash, current) != PasswordVerificationResult.Failed, "The current password is not correct.");
        Guard.That(current != next, "Choose a different password.");
        user.PasswordHash = Hash(user, next);
        user.MustChangePassword = false;
        user.SecurityStamp = Guid.NewGuid().ToString("N");
        db.TrustedDevices.RemoveRange(await db.TrustedDevices.Where(d => d.UserId == userId).ToListAsync());
        await db.SaveChangesAsync();
    }

    // ----- Trusted browsers: PIN-only sign-in on a browser the user has marked (two-step must be on). -----
    public const int DeviceTokenBytes = 32;
    private static string HashToken(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
    private static string NewToken() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(DeviceTokenBytes)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    /// <summary>Remembers this browser for the user and returns the token to put in the browser's cookie.</summary>
    public async Task<string> TrustDeviceAsync(int userId, string label, TimeSpan life)
    {
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId);
        Guard.That(user is { IsActive: true, TotpEnabled: true }, "Two-step sign-in must be on to trust a browser.");
        var token = NewToken();
        db.TrustedDevices.Add(new TrustedDevice
        {
            UserId = userId, TokenHash = HashToken(token), Label = (label ?? "").Length > 200 ? label![..200] : label ?? "",
            CreatedUtc = clock.UtcNow, LastUsedUtc = clock.UtcNow, ExpiresUtc = clock.UtcNow + life
        });
        await db.SaveChangesAsync();
        return token;
    }

    private async Task<TrustedDevice?> ActiveDeviceAsync(string? token)
    {
        if (string.IsNullOrEmpty(token)) return null;
        var hash = HashToken(token);
        var device = await db.TrustedDevices.FirstOrDefaultAsync(d => d.TokenHash == hash);
        if (device is null) return null;
        if (device.ExpiresUtc <= clock.UtcNow) { db.TrustedDevices.Remove(device); await db.SaveChangesAsync(); return null; }
        return device;
    }

    /// <summary>The user name a trusted browser may sign in as with only a code, or null if the browser is not (or no longer) trusted.</summary>
    public async Task<string?> TrustedUserNameAsync(string? token)
    {
        var device = await ActiveDeviceAsync(token);
        if (device is null) return null;
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == device.UserId);
        return user is { IsActive: true, TotpEnabled: true } ? user.UserName : null;
    }

    /// <summary>Sign in on a trusted browser with only the authenticator code. The password is not used.</summary>
    public async Task<LoginResult> SignInWithDeviceAsync(string? token, string? code)
    {
        var device = await ActiveDeviceAsync(token);
        if (device is null) return new LoginResult(null, "This browser is no longer trusted. Sign in with your password.");
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == device.UserId);
        if (user is null || !user.IsActive || user.LockoutUntilUtc > clock.UtcNow || !user.TotpEnabled)
            return new LoginResult(null, Invalid, true);
        if (string.IsNullOrWhiteSpace(code)) return new LoginResult(null, "Enter the 6-digit code from your authenticator app.", true);
        var step = Totp.Verify(protector.Unprotect(user.TotpSecretProtected!), code.Trim(), clock.UtcNow, user.LastTotpStep);
        if (step is null) { await FailAsync(user); return new LoginResult(null, Invalid, true); }
        user.LastTotpStep = step.Value;
        user.FailedCount = 0; user.LockoutUntilUtc = null;
        device.LastUsedUtc = clock.UtcNow;
        await db.SaveChangesAsync();
        return new LoginResult(user, null);
    }

    /// <summary>Drops every trusted browser for a user (after a password or two-step change, or on request).</summary>
    public async Task ForgetDevicesAsync(int userId)
    {
        var devices = await db.TrustedDevices.Where(d => d.UserId == userId).ToListAsync();
        if (devices.Count == 0) return;
        db.TrustedDevices.RemoveRange(devices);
        await db.SaveChangesAsync();
    }

    /// <summary>Drops the one browser holding this token (for a "forget this PC" sign-out).</summary>
    public async Task ForgetDeviceAsync(string? token)
    {
        if (string.IsNullOrEmpty(token)) return;
        var hash = HashToken(token);
        var device = await db.TrustedDevices.FirstOrDefaultAsync(d => d.TokenHash == hash);
        if (device is null) return;
        db.TrustedDevices.Remove(device);
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// Sets a one-time temporary password for another user, unlocks the account and ends their open sessions.
    /// The user must choose a new password at next sign-in. Two-step sign-in is left as it is.
    /// </summary>
    public async Task<(string UserName, string TempPassword)> ResetPasswordAsync(ICurrentUser actor, int id)
    {
        actor.Require(Perm.UserAdmin);
        Guard.That(id != actor.UserId, "Use Change password for your own account.");
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == id);
        Guard.That(user is not null, "That user was not found.");
        var temp = TemporaryPassword();
        user!.PasswordHash = Hash(user, temp);
        user.MustChangePassword = true;
        user.FailedCount = 0; user.LockoutUntilUtc = null;
        user.SecurityStamp = Guid.NewGuid().ToString("N");   // ends this user's open sessions
        db.TrustedDevices.RemoveRange(await db.TrustedDevices.Where(d => d.UserId == id).ToListAsync());
        await db.SaveChangesAsync();
        return (user.UserName, temp);
    }

    /// <summary>12 characters from an alphabet without look-alikes (0/O, 1/l/I), always with letters and digits.</summary>
    public static string TemporaryPassword()
    {
        const string letters = "abcdefghjkmnpqrstuvwxyzABCDEFGHJKLMNPQRSTUVWXYZ", digits = "23456789";
        while (true)
        {
            var chars = Enumerable.Range(0, 12).Select(_ => (letters + digits)[System.Security.Cryptography.RandomNumberGenerator.GetInt32(letters.Length + digits.Length)]).ToArray();
            if (chars.Any(char.IsDigit) && chars.Any(char.IsLetter)) return new string(chars);
        }
    }

    public async Task SaveUserAsync(ICurrentUser actor, int id, string userName, string fullName, UserRole role, bool active,
        decimal maxDiscount, string? newPassword, IReadOnlyCollection<int> shopIds, bool resetTotp, bool forgetDevices = false)
    {
        actor.Require(Perm.UserAdmin);
        var name = userName.Trim().ToLowerInvariant();
        Guard.That(name.Length >= 3 && !string.IsNullOrWhiteSpace(fullName) && Enum.IsDefined(role), "Enter user name, full name and role.");
        Guard.That(maxDiscount is >= 0 and <= 100, "The discount limit is a percentage.");
        Guard.That(!await db.Users.AnyAsync(u => u.UserName == name && u.Id != id), "That user name is taken.");
        var user = id == 0 ? new User() : await db.Users.FirstAsync(u => u.Id == id);
        Guard.That(id != actor.UserId || (active && role == UserRole.Owner), "You cannot remove your own owner access.");
        user.UserName = name; user.FullName = fullName.Trim(); user.Role = role; user.IsActive = active; user.MaxDiscountPercent = maxDiscount;
        if (!string.IsNullOrEmpty(newPassword)) { user.PasswordHash = Hash(user, newPassword); user.MustChangePassword = true; }
        else Guard.That(id != 0, "Set a first password.");
        if (resetTotp) { user.TotpEnabled = false; user.TotpSecretProtected = null; }
        user.SecurityStamp = Guid.NewGuid().ToString("N");   // ends this user's open sessions
        // A new password or a two-step reset makes any trusted browser unsafe, so drop them.
        if (id != 0 && (forgetDevices || resetTotp || !string.IsNullOrEmpty(newPassword)))
            db.TrustedDevices.RemoveRange(await db.TrustedDevices.Where(d => d.UserId == id).ToListAsync());
        if (id == 0) db.Users.Add(user);
        await db.SaveChangesAsync();
        var existing = await db.UserShops.Where(s => s.UserId == user.Id).ToListAsync();
        db.UserShops.RemoveRange(existing.Where(s => !shopIds.Contains(s.ShopId)));
        db.UserShops.AddRange(shopIds.Where(s => existing.All(e => e.ShopId != s)).Select(s => new UserShop { UserId = user.Id, ShopId = s }));
        await db.SaveChangesAsync();
    }
}
