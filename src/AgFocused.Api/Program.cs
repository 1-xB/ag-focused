using System.Text.Json;
using System.Text.Json.Serialization;
using System.Net;
using System.Threading.RateLimiting;
using AgFocused.Api.AdGuard;
using AgFocused.Api.Data;
using AgFocused.Api.Data.Entities;
using AgFocused.Api.Endpoints;
using AgFocused.Api.Profiles;
using AgFocused.Api.Security;
using AgFocused.Api.Sessions;
using AgFocused.Api.Settings;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(
        new JsonStringEnumConverter(JsonNamingPolicy.CamelCase)));
builder.Services
    .AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.Cookie.Name = "ag-focused.auth";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        options.ExpireTimeSpan = TimeSpan.FromHours(12);
        options.SlidingExpiration = true;
        options.Events.OnRedirectToLogin = context =>
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return Task.CompletedTask;
        };
        options.Events.OnRedirectToAccessDenied = context =>
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        };
    });
var knownForwardedProxies = builder.Configuration
    .GetSection("ForwardedHeaders:KnownProxies")
    .Get<string[]>() ?? [];
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    foreach (var proxy in knownForwardedProxies)
    {
        if (!IPAddress.TryParse(proxy, out var address))
        {
            throw new InvalidOperationException(
                $"Forwarded header proxy '{proxy}' is not a valid IP address.");
        }

        options.KnownProxies.Add(address);
    }
});
builder.Services.AddAuthorization();
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("login", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 5,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            }));
});
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ApiExceptionHandler>();

var localDataDirectory = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
if (string.IsNullOrWhiteSpace(localDataDirectory))
{
    localDataDirectory = AppContext.BaseDirectory;
}

var defaultDataDirectory = Path.Combine(localDataDirectory, "ag-focused");
var databasePath = builder.Configuration["Database:Path"]
    ?? Path.Combine(defaultDataDirectory, "ag-focused.db");
Directory.CreateDirectory(
    Path.GetDirectoryName(Path.GetFullPath(databasePath))
    ?? throw new InvalidOperationException("The database path must have a parent directory."));
var dataProtectionKeysPath = builder.Configuration["DataProtection:KeysPath"]
    ?? Path.Combine(defaultDataDirectory, "data-protection-keys");
Directory.CreateDirectory(dataProtectionKeysPath);

var connectionString = builder.Configuration.GetConnectionString("AgFocused")
    ?? $"Data Source={databasePath}";
builder.Services.AddDbContext<AgFocusedDbContext>(options => options.UseSqlite(connectionString));
builder.Services.AddDataProtection()
    .SetApplicationName("ag-focused")
    .PersistKeysToFileSystem(new DirectoryInfo(dataProtectionKeysPath));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<FocusSessionOperationGate>();
builder.Services.AddScoped<IPasswordHasher<AppSettings>, PasswordHasher<AppSettings>>();
builder.Services.AddScoped<AdminAuthenticationService>();
builder.Services.AddScoped<ExtensionTokenService>();
builder.Services.AddScoped<SettingsService>();
builder.Services.AddScoped<IAdGuardSettingsProvider>(
    services => services.GetRequiredService<SettingsService>());
builder.Services.AddScoped<ClientProfileService>();
builder.Services.AddScoped<SessionConfigurationGuard>();
builder.Services.AddScoped<FocusMutationPlanner>();
builder.Services.AddScoped<FocusSessionMutationService>();
builder.Services.AddScoped<FocusSessionLifecycleService>();
builder.Services.AddScoped<FocusSessionControlService>();
builder.Services.AddScoped<FocusSessionRecoveryService>();
builder.Services.AddHostedService<FocusSessionRecoveryWorker>();
builder.Services.AddHttpClient<IAdGuardClient, AdGuardClient>();

var app = builder.Build();

await using (var scope = app.Services.CreateAsyncScope())
{
    var dbContext = scope.ServiceProvider.GetRequiredService<AgFocusedDbContext>();
    await dbContext.Database.MigrateAsync();
}

app.UseForwardedHeaders();
app.UseExceptionHandler();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.UseDefaultFiles();
app.UseStaticFiles();

app.MapGet("/api/health", () => Results.Ok(new { status = "ok" }));
app.MapAuthEndpoints();
app.MapSettingsAndClientEndpoints();
app.MapFocusEndpoints();
app.MapExtensionEndpoints();
app.MapFallback(async context =>
{
    if (context.Request.Path.StartsWithSegments("/api"))
    {
        context.Response.StatusCode = StatusCodes.Status404NotFound;
        return;
    }

    var webRoot = app.Environment.WebRootPath
        ?? Path.Combine(app.Environment.ContentRootPath, "wwwroot");
    var indexPath = Path.Combine(webRoot, "index.html");
    if (!File.Exists(indexPath))
    {
        context.Response.StatusCode = StatusCodes.Status404NotFound;
        return;
    }

    await context.Response.SendFileAsync(indexPath);
});

app.Run();

public partial class Program { }
