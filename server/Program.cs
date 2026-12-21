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
const string defaultDevJwtKey = "SoftForTorg-Dev-Secret-Key-Change-In-Production-32+";
var jwtFromEnv = Environment.GetEnvironmentVariable("SOFTFORTORG_JWT_KEY");
if (!string.IsNullOrWhiteSpace(jwtFromEnv))
    jwtOptions.Key = jwtFromEnv;

var isDefaultJwt = string.Equals(jwtOptions.Key, defaultDevJwtKey, StringComparison.Ordinal);
var missingOrShort = string.IsNullOrWhiteSpace(jwtOptions.Key) || jwtOptions.Key.Length < 32;
if (!builder.Environment.IsDevelopment() && (missingOrShort || isDefaultJwt))
{
    throw new InvalidOperationException(
        "Jwt:Key is missing, too short, or is the default dev secret. Set Jwt:Key (32+ chars) or env SOFTFORTORG_JWT_KEY before production.");
}
if (missingOrShort)
{
    jwtOptions.Key = defaultDevJwtKey;
    Console.WriteLine("WARNING: Using default development JWT key. Do not use in production.");
}
else if (isDefaultJwt)
{
    Console.WriteLine("WARNING: Jwt:Key is the built-in development secret — change it for any shared/LAN deploy.");
}
builder.Services.AddSingleton(jwtOptions);
builder.Services.AddSingleton<LoginRateLimiter>();
builder.Services.AddSingleton<SecretProtector>();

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
            RoleClaimType = System.Security.Claims.ClaimTypes.Role,
            ClockSkew = TimeSpan.FromMinutes(1)
        };
        // SignalR / WebSocket clients pass JWT as ?access_token=
        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                var accessToken = context.Request.Query["access_token"];
                var path = context.HttpContext.Request.Path;
                if (!string.IsNullOrEmpty(accessToken) && path.StartsWithSegments("/hubs"))
                    context.Token = accessToken;
                return Task.CompletedTask;
            }
        };
    });
builder.Services.AddAuthorization(options =>
{
    options.FallbackPolicy = new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .Build();
});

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
builder.Services.AddScoped<XlsxImportService>();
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
builder.Services.AddSingleton<TelemetryIngestService>();
builder.Services.AddHttpContextAccessor();
builder.Services.AddMemoryCache();
builder.Services.AddScoped<WebAuthnService>();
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
builder.Services.AddHttpClient("agent", (sp, c) =>
{
    var cfg = sp.GetRequiredService<IConfiguration>();
    var token = cfg["HardwareAgent:ApiKey"];
    if (!string.IsNullOrWhiteSpace(token))
        c.DefaultRequestHeaders.TryAddWithoutValidation("X-Agent-Key", token);
    c.Timeout = TimeSpan.FromSeconds(5);
});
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
    c.SwaggerDoc("v1", new OpenApiInfo { Title = "SoftForTorg API", Version = "v5.7-wave53" });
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

var corsOrigins = builder.Configuration.GetSection("Cors:Origins").Get<string[]>() ?? [];
builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
    {
        if (corsOrigins.Length > 0)
        {
            policy.WithOrigins(corsOrigins)
                .AllowAnyHeader()
                .AllowAnyMethod()
                .AllowCredentials();
        }
        else if (builder.Environment.IsDevelopment())
        {
            // Dev: Vite (5173) + SignalR. Prefer explicit origins for credentials/WebSockets.
            policy.WithOrigins("http://127.0.0.1:5173", "http://localhost:5173", "http://127.0.0.1:5080", "http://localhost:5080")
                .AllowAnyHeader()
                .AllowAnyMethod()
                .AllowCredentials();
        }
        else
        {
            // Same-origin SPA (wwwroot) — no cross-origin needed.
            policy.SetIsOriginAllowed(_ => false)
                .AllowAnyHeader()
                .AllowAnyMethod();
        }
    });
});

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    var upgrader = scope.ServiceProvider.GetRequiredService<SchemaUpgradeService>();
    await upgrader.RunWithStartupLockAsync(async () =>
    {
        // Wave 8: non-destructive schema upgrade (no EnsureDeleted wipe)
        await upgrader.UpgradeAsync();
        await DbSeeder.SeedAsync(db);
        await scope.ServiceProvider.GetRequiredService<TemplateService>().EnsureDefaultsAsync();
        await AutoBackupHostedService.EnsureDefaultsAsync(db);
    });
    SoftForTorg.Server.Services.HealthControllerVersion.Current =
        SoftForTorg.Server.Controllers.HealthController.AppVersion;
}

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

// Baseline security headers (API + SPA)
app.Use(async (ctx, next) =>
{
    ctx.Response.Headers.TryAdd("X-Content-Type-Options", "nosniff");
    ctx.Response.Headers.TryAdd("X-Frame-Options", "DENY");
    ctx.Response.Headers.TryAdd("Referrer-Policy", "no-referrer");
    ctx.Response.Headers.TryAdd("Permissions-Policy", "camera=(), microphone=(), geolocation=()");
    ctx.Response.Headers.TryAdd("X-Permitted-Cross-Domain-Policies", "none");
    // CSP for SPA: self + inline styles (existing CSS) + same-origin API
    if (!ctx.Request.Path.StartsWithSegments("/api") && !ctx.Request.Path.StartsWithSegments("/hubs"))
    {
        ctx.Response.Headers.TryAdd(
            "Content-Security-Policy",
            "default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data: blob:; " +
            "font-src 'self' data:; connect-src 'self' ws: wss:; frame-ancestors 'none'; base-uri 'self'; form-action 'self'");
    }
    await next();
});

app.UseCors();

var wwwroot = Path.Combine(app.Environment.ContentRootPath, "wwwroot");
if (Directory.Exists(wwwroot))
{
    app.UseDefaultFiles();
    app.UseStaticFiles();
}

app.UseAuthentication();
app.UseAuthorization();
app.UseMiddleware<SoftForTorg.Server.Auth.TokenVersionMiddleware>();
app.MapControllers();
app.MapHub<SoftForTorg.Server.Hubs.AppHub>(SoftForTorg.Server.Hubs.AppHub.Route);

if (Directory.Exists(wwwroot))
    app.MapFallbackToFile("index.html").AllowAnonymous();

var urls = builder.Configuration["Urls"] ?? "http://127.0.0.1:5080";
app.Urls.Clear();
app.Urls.Add(urls);

if (urls.Contains("0.0.0.0", StringComparison.Ordinal) || urls.Contains("+", StringComparison.Ordinal))
    Console.WriteLine("WARNING: API is bound on all interfaces. Prefer 127.0.0.1 for single-PC or put a reverse proxy + TLS in front for LAN.");

Console.WriteLine($"SoftForTorg API: {urls}");
Console.WriteLine($"Database provider: {provider}");
if (!string.Equals(provider, "PostgreSQL", StringComparison.OrdinalIgnoreCase))
    Console.WriteLine($"SQLite: {sqlitePath}");
if (app.Environment.IsDevelopment())
    Console.WriteLine("Dev login: admin / admin  |  cashier / cashier — change passwords before production");
Console.WriteLine("Wave 53 (v5.7) + pilot fiscal (block sale on live fiscal fail)");

app.Run();

public partial class Program;
