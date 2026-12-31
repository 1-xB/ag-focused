using System.Text.Json;
using System.Text.Json.Serialization;
using AgFocused.Api.AdGuard;
using AgFocused.Api.Data;
using AgFocused.Api.Profiles;
using AgFocused.Api.Sessions;
using AgFocused.Api.Settings;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(
        new JsonStringEnumConverter(JsonNamingPolicy.CamelCase)));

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
builder.Services.AddScoped<SettingsService>();
builder.Services.AddScoped<IAdGuardSettingsProvider>(
    services => services.GetRequiredService<SettingsService>());
builder.Services.AddScoped<ClientProfileService>();
builder.Services.AddScoped<FocusMutationPlanner>();
builder.Services.AddScoped<FocusSessionMutationService>();
builder.Services.AddScoped<FocusSessionLifecycleService>();
builder.Services.AddScoped<FocusSessionRecoveryService>();
builder.Services.AddHostedService<FocusSessionRecoveryWorker>();
builder.Services.AddHttpClient<IAdGuardClient, AdGuardClient>();

var app = builder.Build();

await using (var scope = app.Services.CreateAsyncScope())
{
    var dbContext = scope.ServiceProvider.GetRequiredService<AgFocusedDbContext>();
    await dbContext.Database.MigrateAsync();
}

app.MapGet("/api/health", () => Results.Ok(new { status = "ok" }));

app.Run();
