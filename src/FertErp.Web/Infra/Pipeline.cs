using FertErp.Application;
using FertErp.Infrastructure.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;

namespace FertErp.Web.Infra;

/// <summary>Turns a broken business rule into a clear message instead of an error page.</summary>
public sealed class RuleExceptionFilter(ITempDataDictionaryFactory tempData, ILogger<RuleExceptionFilter> log, IModelMetadataProvider metadata) : IExceptionFilter
{
    public void OnException(ExceptionContext context)
    {
        string message;
        if (context.Exception is RuleException) message = context.Exception.Message;
        else if (context.Exception is DbUpdateException)
        {
            log.LogWarning(context.Exception, "Database rejected a change");
            message = "The database rejected this change. It may duplicate an existing record.";
        }
        else return;

        var request = context.HttpContext.Request;
        if (request.Path.StartsWithSegments("/api") || request.ContentType?.StartsWith("application/json") == true)
            context.Result = new BadRequestObjectResult(new { error = message });
        else if (HttpMethods.IsPost(request.Method))
        {
            tempData.GetTempData(context.HttpContext)["Error"] = message;
            // Only the path of a same-site referrer is used, so this cannot redirect elsewhere.
            var back = Uri.TryCreate(request.Headers.Referer, UriKind.Absolute, out var uri) && uri.Authority == request.Host.Value ? uri.PathAndQuery : "/";
            context.Result = new LocalRedirectResult(back.StartsWith("//") ? "/" : back);
        }
        else context.Result = new ViewResult
        {
            ViewName = "RuleError", StatusCode = 400,
            ViewData = new ViewDataDictionary(metadata, context.ModelState) { Model = message }
        };
        context.ExceptionHandled = true;
    }
}

/// <summary>Forces a first-password change, and two-step sign-in for the owner.</summary>
public sealed class AccountSetupMiddleware(RequestDelegate next, IConfiguration config)
{
    public async Task InvokeAsync(HttpContext context)
    {
        if (context.Items[nameof(UserState)] is UserState user && !context.Request.Path.StartsWithSegments("/Account"))
        {
            var target = user.MustChangePassword ? "/Account/ChangePassword"
                : user.Role == Domain.UserRole.Owner && !user.TotpEnabled && config.GetValue("Security:RequireOwnerTwoStep", true) ? "/Account/TwoStep" : null;
            if (target is not null) { context.Response.Redirect(target); return; }
        }
        await next(context);
    }
}

public sealed class AlertWorker(IServiceScopeFactory scopes, ILogger<AlertWorker> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(6));
        do
        {
            try
            {
                using var scope = scopes.CreateScope();
                var added = await scope.ServiceProvider.GetRequiredService<OperationsService>().RaiseAlertsAsync();
                if (added > 0) log.LogInformation("{Count} new alerts", added);
            }
            catch (Exception ex) { log.LogError(ex, "Alert check failed"); }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}

public sealed class FileStore(IConfiguration config, IWebHostEnvironment env)
{
    private static readonly string[] Allowed = { ".pdf", ".jpg", ".jpeg", ".png" };
    private string Root => Path.GetFullPath(Path.Combine(env.ContentRootPath, config["Storage:Uploads"] ?? "App_Data/uploads"));

    /// <summary>Saved outside wwwroot under a random name; the content must match the extension.</summary>
    public async Task<string> SaveAsync(IFormFile file)
    {
        var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
        Guard.That(Allowed.Contains(ext), "Upload a PDF, JPG or PNG file.");
        Guard.That(file.Length is > 4 and <= 5_000_000, "The file must be under 5 MB.");
        var head = new byte[4];
        await using (var s = file.OpenReadStream()) await s.ReadExactlyAsync(head);
        var ok = ext switch
        {
            ".pdf" => head[0] == '%' && head[1] == 'P' && head[2] == 'D' && head[3] == 'F',
            ".png" => head[0] == 0x89 && head[1] == 'P' && head[2] == 'N' && head[3] == 'G',
            _ => head[0] == 0xFF && head[1] == 0xD8
        };
        Guard.That(ok, "The file content does not match its type.");
        Directory.CreateDirectory(Root);
        var name = Guid.NewGuid().ToString("N") + ext;
        await using var target = File.Create(Path.Combine(Root, name));
        await file.CopyToAsync(target);
        return name;
    }

    public (string Path, string ContentType)? Find(string name)
    {
        if (name != Path.GetFileName(name)) return null;
        var path = Path.Combine(Root, name);
        if (!File.Exists(path)) return null;
        return (path, Path.GetExtension(name) switch { ".pdf" => "application/pdf", ".png" => "image/png", _ => "image/jpeg" });
    }
}
