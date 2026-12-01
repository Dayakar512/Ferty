using FertErp.Application;
using FertErp.Infrastructure.Services;
using FertErp.Web.Infra;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace FertErp.Web.Controllers;

public class AccountController(AuthService auth, WebCurrentUser user, IConfiguration config) : Controller
{
    public const string DeviceCookie = "ferterp.device";
    private bool TrustAllowed => config.GetValue("Security:AllowTrustedDevice", true);
    private static CookieOptions DeviceCookieOptions(TimeSpan? life) =>
        new() { HttpOnly = true, Secure = true, SameSite = SameSiteMode.Lax, Path = "/", MaxAge = life };

    [AllowAnonymous, HttpGet]
    public async Task<IActionResult> Login(string? returnUrl, bool full = false)
    {
        ViewBag.ReturnUrl = returnUrl;
        ViewBag.AllowTrust = TrustAllowed;
        var token = Request.Cookies[DeviceCookie];
        if (!full && TrustAllowed && token is not null)
        {
            var name = await auth.TrustedUserNameAsync(token);
            if (name is not null) { ViewBag.DeviceMode = true; ViewBag.DeviceUser = name; }
            else Response.Cookies.Delete(DeviceCookie, DeviceCookieOptions(null));
        }
        return View();
    }

    [AllowAnonymous, HttpPost, EnableRateLimiting("login")]
    public async Task<IActionResult> Login(string? userName, string? password, string? code, string? returnUrl,
        bool deviceMode = false, bool rememberDevice = false)
    {
        var token = Request.Cookies[DeviceCookie];
        var onTrusted = deviceMode && TrustAllowed && !string.IsNullOrEmpty(token);
        var result = onTrusted ? await auth.SignInWithDeviceAsync(token, code) : await auth.SignInAsync(userName ?? "", password ?? "", code);

        if (result.User is null)
        {
            ViewBag.Error = result.Error; ViewBag.ReturnUrl = returnUrl; ViewBag.AllowTrust = TrustAllowed;
            // A trusted browser that is no longer valid drops back to the full password form.
            if (onTrusted && !result.NeedsCode) { Response.Cookies.Delete(DeviceCookie, DeviceCookieOptions(null)); return View(); }
            ViewBag.NeedsCode = result.NeedsCode;
            if (onTrusted) { ViewBag.DeviceMode = true; ViewBag.DeviceUser = await auth.TrustedUserNameAsync(token); }
            else ViewBag.UserName = userName;
            return View();
        }

        // On a full sign-in, remember this browser when asked and two-step is on.
        if (!onTrusted && rememberDevice && TrustAllowed && result.User.TotpEnabled)
        {
            var life = TimeSpan.FromDays(config.GetValue("Security:TrustedDeviceDays", 30));
            var newToken = await auth.TrustDeviceAsync(result.User.Id, Request.Headers.UserAgent.ToString(), life);
            Response.Cookies.Append(DeviceCookie, newToken, DeviceCookieOptions(life));
        }

        await HttpContext.SignInAsync(SessionValidator.Principal(result.User));
        return LocalRedirect(Url.IsLocalUrl(returnUrl) ? returnUrl! : "/");
    }

    /// <summary>Signs out and forgets this browser, so the next sign-in needs the password again.</summary>
    [HttpPost]
    public async Task<IActionResult> ForgetThisPc()
    {
        await auth.ForgetDeviceAsync(Request.Cookies[DeviceCookie]);
        Response.Cookies.Delete(DeviceCookie, DeviceCookieOptions(null));
        await HttpContext.SignOutAsync();
        TempData["Message"] = "This PC is no longer trusted. Sign in with your password.";
        return RedirectToAction(nameof(Login));
    }

    [HttpPost]
    public async Task<IActionResult> Logout() { await HttpContext.SignOutAsync(); return RedirectToAction(nameof(Login)); }

    [HttpGet] public IActionResult ChangePassword() => View();
    [HttpPost]
    public async Task<IActionResult> ChangePassword(string current, string next, string confirm)
    {
        Guard.That(next == confirm, "The new passwords do not match.");
        await auth.ChangePasswordAsync(user.UserId, current ?? "", next ?? "");
        await HttpContext.SignOutAsync();
        Response.Cookies.Delete(DeviceCookie, DeviceCookieOptions(null));   // trusted browsers were dropped
        TempData["Message"] = "Password changed. Sign in again.";
        return RedirectToAction(nameof(Login));
    }

    [HttpGet]
    public async Task<IActionResult> TwoStep()
    {
        var enabled = (HttpContext.Items[nameof(UserState)] as UserState)!.TotpEnabled;
        ViewBag.Enabled = enabled;
        ViewBag.Secret = enabled ? null : await auth.BeginTotpAsync(user.UserId);
        ViewBag.UserName = user.UserName;
        return View();
    }
    [HttpPost]
    public async Task<IActionResult> TwoStep(string code)
    {
        await auth.EnableTotpAsync(user.UserId, code);
        TempData["Message"] = "Two-step sign-in is on.";
        return RedirectToAction("Index", "Home");
    }

    [HttpPost]
    public IActionResult SwitchShop(int shopId)
    {
        if (user.ShopIds.Contains(shopId))
            Response.Cookies.Append(WebCurrentUser.ShopCookie, shopId.ToString(),
                new CookieOptions { HttpOnly = true, Secure = true, SameSite = SameSiteMode.Lax, MaxAge = TimeSpan.FromDays(30) });
        return RedirectToAction("Index", "Home");
    }

    public IActionResult Denied() { Response.StatusCode = 403; return View(); }
}
