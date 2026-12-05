using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using SoftForTorg.Server.Data;
using SoftForTorg.Server.Domain;
using SoftForTorg.Server.Services;

var builder = WebApplication.CreateBuilder(args);

var dataDir = Path.Combine(
    Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
    "SoftForTorg");
Directory.CreateDirectory(dataDir);

var provider = builder.Configuration["Database:Provider"] ?? "Sqlite";
var configuredSqlite = builder.Configuration["Database:SqlitePath"];
var sqlitePath = string.IsNullOrWhiteSpace(configuredSqlite)
    ? Path.Combine(dataDir, "softfortorg.db")
    : configuredSqlite;
var pgConnection = builder.Configuration.GetConnectionString("PostgreSQL")
    ?? "Host=localhost;Port=5432;Database=softfortorg;Username=softfortorg;Password=softfortorg";

builder.Services.AddDbContext<AppDbContext>(options =>
{
    if (string.Equals(provider, "PostgreSQL", StringComparison.OrdinalIgnoreCase))
        options.UseNpgsql(pgConnection);
    else
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(sqlitePath));
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);
        options.UseSqlite($"Data Source={sqlitePath}");
    }
});

var jwtOptions = new JwtOptions();
builder.Configuration.GetSection("Jwt").Bind(jwtOptions);
if (string.IsNullOrWhiteSpace(jwtOptions.Key) || jwtOptions.Key.Length < 32)
    jwtOptions.Key = "SoftForTorg-Dev-Secret-Key-Change-In-Production-32+";
builder.Services.AddSingleton(jwtOptions);

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwtOptions.Issuer,
            ValidAudience = jwtOptions.Audience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtOptions.Key)),
            NameClaimType = "sub",
            RoleClaimType = System.Security.Claims.ClaimTypes.Role
        };
    });
builder.Services.AddAuthorization();

builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<SequenceService>();
builder.Services.AddScoped<StockService>();
builder.Services.AddScoped<PricingService>();
builder.Services.AddScoped<MarketingService>();
builder.Services.AddScoped<DocumentService>();
builder.Services.AddScoped<CashShiftService>();
builder.Services.AddScoped<AuditService>();
builder.Services.AddScoped<BackupService>();
builder.Services.AddScoped<ImportExportService>();
builder.Services.AddScoped<ReportService>();
builder.Services.AddScoped<PrintService>();
builder.Services.AddScoped<PrroService>();
builder.Services.AddScoped<OfflineQueueService>();
builder.Services.AddScoped<LocationService>();
builder.Services.AddScoped<SerialService>();
builder.Services.AddScoped<RepairService>();
builder.Services.AddScoped<ProductionService>();
builder.Services.AddScoped<PayrollService>();
builder.Services.AddScoped<StockLimitService>();
builder.Services.AddScoped<ShippingService>();
builder.Services.AddScoped<MarketplaceService>();
builder.Services.AddScoped<MessagingService>();
builder.Services.AddScoped<BankService>();
builder.Services.AddScoped<TaxService>();
builder.Services.AddScoped<PeriodService>();
builder.Services.AddScoped<TemplateService>();
builder.Services.AddScoped<NotificationService>();
builder.Services.AddScoped<InventoryOfflineService>();
builder.Services.AddScoped<DashboardService>();
builder.Services.AddScoped<PriceHistoryService>();
builder.Services.AddScoped<SchemaUpgradeService>();
builder.Services.AddScoped<UpdateCheckService>();
builder.Services.AddScoped<MultiStoreSyncService>();
builder.Services.AddScoped<IntegrityService>();
builder.Services.AddScoped<SoftDeleteService>();
builder.Services.AddScoped<DiagnosticsService>();
builder.Services.AddScoped<SalesByCashierService>();
builder.Services.AddSingleton<ReleaseNotesService>();
builder.Services.AddScoped<MedocExportService>();
builder.Services.AddScoped<CashierStationService>();
builder.Services.AddScoped<HeldReceiptService>();
builder.Services.AddScoped<CashBookService>();
builder.Services.AddScoped<SettlementService>();
builder.Services.AddScoped<DistributionService>();
builder.Services.AddScoped<SaleSerialService>();
builder.Services.AddScoped<InventoryVarianceService>();
builder.Services.AddHostedService<AutoBackupHostedService>();
builder.Services.AddSingleton<CheckboxSessionService>();
builder.Services.AddSingleton<IPrroProvider, MockPrroProvider>();
builder.Services.AddSingleton<IPrroProvider, CheckboxPrroProvider>();
builder.Services.AddHttpClient("agent");
builder.Services.AddHttpClient("checkbox", c =>
{
    c.Timeout = TimeSpan.FromSeconds(30);
});
builder.Services.AddHttpClient("novaposhta", c =>
{
    c.Timeout = TimeSpan.FromSeconds(30);
});
builder.Services.AddHttpClient("prom", c =>
{
    c.Timeout = TimeSpan.FromSeconds(30);
});
builder.Services.AddSignalR();
builder.Services.AddSingleton<SoftForTorg.Server.Hubs.IRealtimeNotifier, SoftForTorg.Server.Hubs.SignalRRealtimeNotifier>();

// Wave 9+: Windows Service
builder.Host.UseWindowsService();

builder.Services.AddControllers().AddJsonOptions(o =>
{
    o.JsonSerializerOptions.ReferenceHandler = System.Text.Json.Serialization.ReferenceHandler.IgnoreCycles;
    o.JsonSerializerOptions.DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull;
});
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo { Title = "SoftForTorg API", Version = "v2.7-wave19" });
    c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Description = "JWT: Bearer {token}",
        Name = "Authorization",
        In = ParameterLocation.Header,
        Type = SecuritySchemeType.Http,
        Scheme = "bearer"
    });
    c.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" }
            },
            Array.Empty<string>()
        }
    });
});

builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
        policy.AllowAnyHeader().AllowAnyMethod().AllowAnyOrigin()
            // SignalR over WebSockets needs credentials-friendly CORS when using JWT via query later;
            // for LAN dev we allow any origin (no credentials on fetch).
            );
});

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    // Wave 8: non-destructive schema upgrade (no EnsureDeleted wipe)
    await scope.ServiceProvider.GetRequiredService<SchemaUpgradeService>().UpgradeAsync();
    await DbSeeder.SeedAsync(db);
    await scope.ServiceProvider.GetRequiredService<TemplateService>().EnsureDefaultsAsync();
    await AutoBackupHostedService.EnsureDefaultsAsync(db);
    SoftForTorg.Server.Services.HealthControllerVersion.Current =
        SoftForTorg.Server.Controllers.HealthController.AppVersion;
}

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseCors();

var wwwroot = Path.Combine(app.Environment.ContentRootPath, "wwwroot");
if (Directory.Exists(wwwroot))
{
    app.UseDefaultFiles();
    app.UseStaticFiles();
}

app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.MapHub<SoftForTorg.Server.Hubs.AppHub>(SoftForTorg.Server.Hubs.AppHub.Route);

if (Directory.Exists(wwwroot))
    app.MapFallbackToFile("index.html");

var urls = builder.Configuration["Urls"] ?? "http://0.0.0.0:5080";
app.Urls.Clear();
app.Urls.Add(urls);

Console.WriteLine($"SoftForTorg API: {urls}");
Console.WriteLine($"Database provider: {provider}");
if (!string.Equals(provider, "PostgreSQL", StringComparison.OrdinalIgnoreCase))
    Console.WriteLine($"SQLite: {sqlitePath}");
Console.WriteLine("Login: admin / admin  |  cashier / cashier | Wave 19 (v2.7 pilot fiscal)");

app.Run();

public partial class Program;
