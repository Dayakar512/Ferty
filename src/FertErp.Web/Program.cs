using System.Globalization;
using System.Threading.RateLimiting;
using FertErp.Application;
using FertErp.Infrastructure;
using FertErp.Infrastructure.Services;
using FertErp.Web.Infra;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
var config = builder.Configuration;

builder.Services.AddControllersWithViews(o =>
{
    o.Filters.Add(new AutoValidateAntiforgeryTokenAttribute());
    o.Filters.Add<RuleExceptionFilter>();
    // Required fields are checked by the business rules, which give clearer messages.
    o.SuppressImplicitRequiredAttributeForNonNullableReferenceTypes = true;
});
builder.Services.AddAntiforgery(o => o.HeaderName = "RequestVerificationToken");
builder.Services.AddDbContext<FertDbContext>(o => o.UseSqlServer(config.GetConnectionString("FertErp")));
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<WebCurrentUser>();
builder.Services.AddScoped<ICurrentUser>(s => s.GetRequiredService<WebCurrentUser>());
builder.Services.AddSingleton<IClock, SystemClock>();
builder.Services.AddSingleton<IDbPrimitives, SqlServerPrimitives>();
builder.Services.AddSingleton<ISecretProtector, DataProtectionSecretProtector>();
builder.Services.AddSingleton<FileStore>();
builder.Services.AddScoped<PostingContext>();
builder.Services.AddScoped<SalesService>();
builder.Services.AddScoped<PurchaseService>();
builder.Services.AddScoped<StockService>();
builder.Services.AddScoped<MoneyService>();
builder.Services.AddScoped<ApprovalService>();
builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<OperationsService>();
builder.Services.AddScoped<ImportService>();
builder.Services.AddScoped<ReportService>();
builder.Services.AddHostedService<AlertWorker>();
builder.Services.AddDataProtection().SetApplicationName("FertErp")
    .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(builder.Environment.ContentRootPath, config["Storage:Keys"] ?? "App_Data/keys")));

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(o =>
{
    o.LoginPath = "/Account/Login";
    o.AccessDeniedPath = "/Account/Denied";
    o.ExpireTimeSpan = TimeSpan.FromMinutes(config.GetValue("Security:SessionMinutes", 20));
    o.SlidingExpiration = true;
    o.Cookie.HttpOnly = true;
    o.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    o.Cookie.SameSite = SameSiteMode.Lax;
    o.Events.OnValidatePrincipal = SessionValidator.ValidateAsync;
});
builder.Services.AddAuthorization(o => o.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy("login", context => RateLimitPartition.GetFixedWindowLimiter(context.Connection.RemoteIpAddress?.ToString() ?? "-",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromMinutes(1) }));
});

var culture = (CultureInfo)CultureInfo.GetCultureInfo("en-IN").Clone();
// Forms post ISO dates and dot decimals.
culture.DateTimeFormat.ShortDatePattern = "dd-MM-yyyy";
CultureInfo.DefaultThreadCurrentCulture = culture;
CultureInfo.DefaultThreadCurrentUICulture = culture;

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<FertDbContext>();
    await Seeder.SeedAsync(db, config["Seed:OwnerPassword"], IndiaTime.Today(DateTime.UtcNow));
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}
app.UseHttpsRedirection();
app.Use(async (context, next) =>
{
    var h = context.Response.Headers;
    h["X-Content-Type-Options"] = "nosniff";
    h["X-Frame-Options"] = "DENY";
    h["Referrer-Policy"] = "same-origin";
    h["Content-Security-Policy"] = "default-src 'self'; img-src 'self' data:; style-src 'self' 'unsafe-inline'; object-src 'none'; frame-ancestors 'none'";
    await next();
});
app.UseStaticFiles();
app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.UseMiddleware<AccountSetupMiddleware>();
app.Use(async (context, next) =>
{
    // Pages with business or farmer data are not cached by the browser.
    context.Response.Headers.CacheControl = "no-store";
    await next();
});
app.MapControllerRoute("default", "{controller=Home}/{action=Index}/{id?}");
app.Run();

public partial class Program { }
