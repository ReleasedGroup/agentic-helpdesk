using Helpdesk.Server.Components;
using Helpdesk.Server.Auth;
using Helpdesk.Server.Data;
using Helpdesk.Shared.Contracts;
using Helpdesk.Server.Storage;
using Helpdesk.Server.Attachments;
using Helpdesk.Server.Avatars;
using Helpdesk.Server.Security;
using Azure.Storage.Blobs;
using Azure;
using Azure.Identity;
using Azure.Monitor.OpenTelemetry.AspNetCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using System.IO;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Components;
using System.Threading.RateLimiting;
using OpenTelemetry.Resources;
using Helpdesk.Server.Notifications;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Helpdesk.Shared.Auth;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.Extensions.Options;
using Helpdesk.Server.AI;
using Microsoft.Data.Sqlite;




var builder = WebApplication.CreateBuilder(args);

// Logging configuration & scopes
// - Honor filters from configuration (Logging section)
// - Enrich logs with Activity/Trace identifiers for correlation
builder.Logging.AddConfiguration(builder.Configuration.GetSection("Logging"));
builder.Logging.Configure(o =>
{
    o.ActivityTrackingOptions =
        ActivityTrackingOptions.SpanId |
        ActivityTrackingOptions.TraceId |
        ActivityTrackingOptions.ParentId |
        ActivityTrackingOptions.Baggage |
        ActivityTrackingOptions.Tags;
});

// Add services to the container.
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

// Real-time notifications
builder.Services.AddSignalR();
builder.Services.AddSingleton<IRealtimeNotifier, SignalRRealtimeNotifier>();

// Antiforgery
builder.Services.AddAntiforgery(options =>
{
    // Use a well-known header for API requests from the Blazor Server HttpClient
    options.HeaderName = "RequestVerificationToken";
});

// HttpClient for server-side components
// Use current request's scheme/host/port to ensure correct base address in tests and production.
// Attach antiforgery token automatically for unsafe HTTP methods.
builder.Services.AddHttpContextAccessor();
builder.Services.AddTransient<Helpdesk.Server.Security.AntiforgeryHandler>();
// Internal client used by AntiforgeryHandler to fetch tokens when HttpContext is not available (no additional handlers)
builder.Services.AddHttpClient("antiforgery-fetch");
// Compatibility shim registration (see AntiforgeryStateProvider.cs)
builder.Services.AddSingleton<Helpdesk.Server.Security.AntiforgeryStateProvider>();
builder.Services.AddHttpClient("server", (sp, client) =>
{
    // Resolve base address safely across contexts:
    // - Prefer HttpContext when present (API/integration tests)
    // - Use NavigationManager within Blazor circuits (HttpContext is null there)
    // - Fall back to localhost during background tasks

    var httpContext = sp.GetRequiredService<IHttpContextAccessor>().HttpContext;
    if (httpContext?.Request is { } req)
    {
        var host = req.Host;
        var scheme = req.Scheme;
        var port = host.Port ?? httpContext.Connection.LocalPort;

        // Build base address from request; include non-default port when available
        var ub = new UriBuilder(scheme, host.Host)
        {
            Port = -1,
            Path = "/"
        };
        var defaultPort = string.Equals(scheme, "https", StringComparison.OrdinalIgnoreCase) ? 443 : 80;
        if (port > 0 && port != defaultPort)
        {
            ub.Port = port;
        }
        else if (port <= 0)
        {
            // In test server or certain reverse-proxy scenarios LocalPort may be 0/unknown.
            // Fall back to a sensible local dev base to avoid hitting localhost:80.
            client.BaseAddress = new Uri("http://localhost:5173/");
            return;
        }
        client.BaseAddress = ub.Uri;
        return;
    }

    // In Blazor Server circuits there is no HttpContext.
    // Attempt to use NavigationManager, but avoid resolving it from the root provider which throws.
    try
    {
        var navigation = sp.GetService<NavigationManager>();
        if (navigation is not null)
        {
            client.BaseAddress = new Uri(navigation.BaseUri);
            return;
        }
    }
    catch (InvalidOperationException)
    {
        // Occurs when attempting to resolve scoped NavigationManager from the root provider.
        // Ignore and fall back below.
    }

    // Last resort fallback for non-HTTP/non-circuit contexts (e.g., background tasks/tests).
    client.BaseAddress = new Uri("http://localhost:5173/");
})
.AddHttpMessageHandler<Helpdesk.Server.Security.AntiforgeryHandler>();
builder.Services.AddScoped(sp => sp.GetRequiredService<IHttpClientFactory>().CreateClient("server"));

// Data Protection (used for environment secret encryption)
builder.Services.AddDataProtection();
builder.Services.AddSingleton<IEnvironmentSecretProtector, EnvironmentSecretProtector>();
builder.Services.AddSingleton<IAuditLogger, AuditLogger>();

// Bind attachment upload validation options (size/type whitelists)
builder.Services.Configure<AttachmentUploadOptions>(builder.Configuration.GetSection("Attachments"));

// Persist Data Protection keys to Azure Blob Storage when configured,
// and optionally protect keys with Azure Key Vault.
// See docs/technical.md §14 and docs/deployment.md for environment variables.
// Persist keys to the filesystem when running on App Service or when a directory is configured.
// This avoids cookie invalidation across restarts and container recycling.
var dpDir = builder.Configuration["DataProtection:Directory"]
    ?? builder.Configuration["DataProtection__Directory"]
    ?? (Environment.GetEnvironmentVariable("WEBSITE_SITE_NAME") is null ? null : "/home/data-protection-keys");
if (!string.IsNullOrWhiteSpace(dpDir))
{
    Directory.CreateDirectory(dpDir!);
    builder.Services.AddDataProtection()
        .PersistKeysToFileSystem(new DirectoryInfo(dpDir!));
}

// Authorization policies (roles will be provided once Identity is configured).
builder.Services.AddAppAuthorization();

// Authentication: Cookie-based for local auth
builder.Services.AddAuthentication(options =>
{
    options.DefaultAuthenticateScheme = IdentityConstants.ApplicationScheme;
    options.DefaultChallengeScheme = IdentityConstants.ApplicationScheme;
    options.DefaultSignInScheme = IdentityConstants.ApplicationScheme;
})
.AddIdentityCookies();

// ProblemDetails customization (adds trace id, machine name)
builder.Services.AddProblemDetails(options =>
{
    options.CustomizeProblemDetails = ctx =>
    {
        ctx.ProblemDetails.Extensions["traceId"] = ctx.HttpContext.TraceIdentifier;
        ctx.ProblemDetails.Extensions["nodeId"] = Environment.MachineName;
    };
});

// AI / OpenAI client
// Configuration precedence: explicit env vars OPENAI_API_KEY, AI__Model.
// Falls back to configuration section "AI" for local appsettings.
builder.Services.Configure<AiOptions>(o =>
{
    o.ApiKey = builder.Configuration["OPENAI_API_KEY"]
        ?? builder.Configuration["AI:ApiKey"]
        ?? builder.Configuration["AI__ApiKey"];
    o.Model = builder.Configuration["AI:Model"]
        ?? builder.Configuration["AI__Model"]
        ?? o.Model;
    if (int.TryParse(builder.Configuration["AI:TimeoutSeconds"] ?? builder.Configuration["AI__TimeoutSeconds"], out var s) && s > 0)
        o.Timeout = TimeSpan.FromSeconds(s);
});

var aiKey = builder.Configuration["OPENAI_API_KEY"]
    ?? builder.Configuration["AI:ApiKey"]
    ?? builder.Configuration["AI__ApiKey"];
if (!string.IsNullOrWhiteSpace(aiKey))
{
    builder.Services
        .AddHttpClient<IOpenAiClient, OpenAiClient>("openai", (sp, client) =>
        {
            var opts = sp.GetRequiredService<IOptions<AiOptions>>().Value;
            client.BaseAddress = new Uri("https://api.openai.com/v1/");
            client.Timeout = opts.Timeout;
            client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", opts.ApiKey);
            client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
        });
}
else
{
    builder.Services.AddSingleton<IOpenAiClient, NoopOpenAiClient>();
}

// AI triage configuration and services
// Global AI feature switch: when disabled, AI background workers and UI should be off
var aiFeatureEnabled = builder.Configuration.GetValue<bool?>("AI:Enabled")
    ?? builder.Configuration.GetValue<bool?>("AI__Enabled")
    ?? false;

builder.Services.Configure<AiTriageOptions>(o =>
{
    if (bool.TryParse(builder.Configuration["AiTriage:Enabled"] ?? builder.Configuration["AiTriage__Enabled"], out var enabled))
        o.Enabled = enabled;
    if (int.TryParse(builder.Configuration["AiTriage:IntervalSeconds"] ?? builder.Configuration["AiTriage__IntervalSeconds"], out var secs) && secs > 0)
        o.Interval = TimeSpan.FromSeconds(secs);
    if (int.TryParse(builder.Configuration["AiTriage:MaxTicketsPerRun"] ?? builder.Configuration["AiTriage__MaxTicketsPerRun"], out var max) && max > 0)
        o.MaxTicketsPerRun = max;
});
// Safety options: thresholds for confidence and max exchanges
builder.Services.Configure<AiSafetyOptions>(o =>
{
    if (double.TryParse(builder.Configuration["AiSafety:ConfidenceThreshold"] ?? builder.Configuration["AiSafety__ConfidenceThreshold"], out var thr) && thr >= 0 && thr <= 1)
        o.ConfidenceThreshold = thr;
    if (int.TryParse(builder.Configuration["AiSafety:MaxAiExchangesPerTicket"] ?? builder.Configuration["AiSafety__MaxAiExchangesPerTicket"], out var max) && max >= 0)
        o.MaxAiExchangesPerTicket = max;
    if (int.TryParse(builder.Configuration["AiSafety:MaxPromptChars"] ?? builder.Configuration["AiSafety__MaxPromptChars"], out var maxChars) && maxChars > 0)
        o.MaxPromptChars = maxChars;
});
builder.Services.AddScoped<IAiTriageService, AiTriageService>();
// Only register the triage background worker when the global AI feature is enabled
if (aiFeatureEnabled)
{
    builder.Services.AddHostedService<AiTriageWorker>();
}
builder.Services.AddSingleton<Helpdesk.Server.Security.ISensitiveDataRedactor, Helpdesk.Server.Security.SensitiveDataRedactor>();

// EF Core (SQLite by default; Npgsql when a PostgreSQL connection string is provided) and Identity setup
var rawConnStr = builder.Configuration.GetConnectionString("Default")
    ?? builder.Configuration["ConnectionStrings__Default"]
    ?? "Data Source=helpdesk.db";

static string NormalizeSqliteConnectionString(string connectionString, string? homeDir, string contentRoot)
{
    var builder = new SqliteConnectionStringBuilder(connectionString);
    var dataSource = builder.DataSource;
    if (string.IsNullOrWhiteSpace(dataSource))
        dataSource = "helpdesk.db";

    if (!Path.IsPathRooted(dataSource))
    {
        var baseDir = string.IsNullOrWhiteSpace(homeDir) ? contentRoot : Path.Combine(homeDir!, "data");
        try { Directory.CreateDirectory(baseDir); } catch { /* best-effort */ }
        var fileName = Path.GetFileName(dataSource);
        builder.DataSource = Path.Combine(baseDir, string.IsNullOrWhiteSpace(fileName) ? "helpdesk.db" : fileName);
    }

    if (!builder.TryGetValue("Cache", out _))
        builder["Cache"] = "Shared";

    return builder.ToString();
}

var normalizedConnStr = NormalizeSqliteConnectionString(
    rawConnStr,
    Environment.GetEnvironmentVariable("HOME"),
    builder.Environment.ContentRootPath);

builder.Services.AddDbContext<ApplicationDbContext>(opt =>
{
    opt.UseSqlite(normalizedConnStr);
});

builder.Services
    .AddIdentityCore<ApplicationUser>(o =>
    {
        o.User.RequireUniqueEmail = true;
        // Password policy (overridable via configuration)
        o.Password.RequiredLength = builder.Configuration.GetValue<int?>("Identity:Password:RequiredLength") ?? 8;
        o.Password.RequireDigit = builder.Configuration.GetValue<bool?>("Identity:Password:RequireDigit") ?? true;
        o.Password.RequireLowercase = builder.Configuration.GetValue<bool?>("Identity:Password:RequireLowercase") ?? true;
        o.Password.RequireUppercase = builder.Configuration.GetValue<bool?>("Identity:Password:RequireUppercase") ?? true;
        o.Password.RequireNonAlphanumeric = builder.Configuration.GetValue<bool?>("Identity:Password:RequireNonAlphanumeric") ?? false;
        o.Password.RequiredUniqueChars = builder.Configuration.GetValue<int?>("Identity:Password:RequiredUniqueChars") ?? 1;
        // Email confirmation requirement
        o.SignIn.RequireConfirmedEmail = builder.Configuration.GetValue<bool?>("Identity:RequireConfirmedEmail") ?? false;
    })
    .AddRoles<ApplicationRole>()
    .AddSignInManager()
    .AddEntityFrameworkStores<ApplicationDbContext>()
    .AddDefaultTokenProviders();

// Data access (DAOs)
builder.Services.AddScoped<ICustomerAccountDao, CustomerAccountDao>();
builder.Services.AddScoped<IAiAgentProfileDao, AiAgentProfileDao>();
builder.Services.AddScoped<Helpdesk.Server.Knowledge.IKnowledgeSearchService, Helpdesk.Server.Knowledge.DefaultKnowledgeSearchService>();
builder.Services.Configure<AttachmentUploadOptions>(builder.Configuration.GetSection("Attachments"));
builder.Services.Configure<AvatarUploadOptions>(builder.Configuration.GetSection("Avatars"));

// Health checks
// - Liveness: no external dependencies
// - Readiness: DB (and Blob when configured)
var healthChecks = builder.Services.AddHealthChecks()
    .AddDbContextCheck<ApplicationDbContext>("db", tags: ["ready"]);

// Attachment storage: support ConnectionString, SAS + ServiceUri, or Managed Identity + ServiceUri
builder.Services.AddSingleton<OptionalBlobServiceClient>(sp =>
{
    var cfg = sp.GetRequiredService<IConfiguration>();
    var blobConn = cfg["Storage:Blob:ConnectionString"];
    var serviceUri = cfg["Storage:Blob:ServiceUri"] ?? cfg["Storage:Blob:AccountUrl"];
    var sasToken = cfg["Storage:Blob:SasToken"];
    var useMsi = cfg.GetValue<bool?>("Storage:Blob:UseManagedIdentity") ?? false;

    BlobServiceClient? client = null;
    if (!string.IsNullOrWhiteSpace(blobConn))
    {
        client = new BlobServiceClient(blobConn);
    }
    if (!string.IsNullOrWhiteSpace(serviceUri) && !string.IsNullOrWhiteSpace(sasToken))
    {
        client = new BlobServiceClient(new Uri(serviceUri!), new AzureSasCredential(sasToken!));
    }
    if (!string.IsNullOrWhiteSpace(serviceUri) && useMsi)
    {
        client = new BlobServiceClient(new Uri(serviceUri!), new DefaultAzureCredential());
    }
    return new Helpdesk.Server.Storage.OptionalBlobServiceClient(client);
});

builder.Services.AddSingleton<IAttachmentStorage>(sp =>
{
    var loggerBlob = sp.GetRequiredService<ILogger<AzureBlobAttachmentStorage>>();
    var loggerLocal = sp.GetRequiredService<ILogger<LocalFileAttachmentStorage>>();
    var cfg = sp.GetRequiredService<IConfiguration>();
    var holder = sp.GetRequiredService<Helpdesk.Server.Storage.OptionalBlobServiceClient>();
    if (holder.Client is not null)
    {
        return new AzureBlobAttachmentStorage(holder.Client, cfg, loggerBlob);
    }
    return new LocalFileAttachmentStorage(cfg, loggerLocal);
});

// Avatar storage mirrors attachment storage choice (Blob when configured; otherwise local filesystem)
builder.Services.AddSingleton<IAvatarStorage>(sp =>
{
    var loggerBlob = sp.GetRequiredService<ILogger<AzureBlobAvatarStorage>>();
    var loggerLocal = sp.GetRequiredService<ILogger<LocalFileAvatarStorage>>();
    var cfg = sp.GetRequiredService<IConfiguration>();
    var holder = sp.GetRequiredService<Helpdesk.Server.Storage.OptionalBlobServiceClient>();
    if (holder.Client is not null)
    {
        return new AzureBlobAvatarStorage(holder.Client, cfg, loggerBlob);
    }
    return new LocalFileAvatarStorage(cfg, loggerLocal);
});

// Add Blob readiness health check; it short-circuits when Blob is not configured
healthChecks.Add(new HealthCheckRegistration(
    "blob",
    sp => new BlobServiceHealthCheck(sp.GetRequiredService<Helpdesk.Server.Storage.OptionalBlobServiceClient>().Client),
    null,
    new[] { "ready" }));

// Email sending
// Prefer ACS Email when configured; otherwise fall back to SMTP; otherwise Noop.
var acsSection = builder.Configuration.GetSection("Email:ACS");
var smtpSection = builder.Configuration.GetSection("Email:Smtp");

builder.Services.Configure<Helpdesk.Server.Notifications.AcsEmailOptions>(acsSection);
builder.Services.Configure<Helpdesk.Server.Notifications.SmtpOptions>(smtpSection);

var acsConfigured = !string.IsNullOrWhiteSpace(acsSection["ConnectionString"]) || !string.IsNullOrWhiteSpace(acsSection["Endpoint"]);
var smtpConfigured = !string.IsNullOrWhiteSpace(smtpSection["Host"]);

if (acsConfigured)
{
    builder.Services.AddScoped<Helpdesk.Server.Notifications.IEmailSender, Helpdesk.Server.Notifications.AcsEmailSender>();
}
else if (smtpConfigured)
{
    builder.Services.AddScoped<Helpdesk.Server.Notifications.IEmailSender, Helpdesk.Server.Notifications.SmtpEmailSender>();
}
else
{
    builder.Services.AddScoped<Helpdesk.Server.Notifications.IEmailSender, Helpdesk.Server.Notifications.NoopEmailSender>();
}

// Background dispatcher for EmailOutbox
builder.Services.AddHostedService<Helpdesk.Server.Notifications.EmailDispatcher>();

// Rate Limiting — throttle anonymous ticket creation per IP
builder.Services.AddRateLimiter(options =>
{
    var permitLimit = builder.Configuration.GetValue<int?>("RateLimiting:PublicTickets:PermitLimit") ?? 5;
    var windowSeconds = builder.Configuration.GetValue<int?>("RateLimiting:PublicTickets:WindowSeconds") ?? 60;
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("public-ticket", httpContext =>
        RateLimitPartition.GetTokenBucketLimiter(
            httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new TokenBucketRateLimiterOptions
            {
                TokenLimit = permitLimit,
                QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                QueueLimit = 0,
                ReplenishmentPeriod = TimeSpan.FromSeconds(windowSeconds),
                TokensPerPeriod = permitLimit,
                AutoReplenishment = true
            }));
});

// Observability: Azure Monitor OpenTelemetry (enabled when connection string provided)
// Honors: AzureMonitor:ConnectionString or APPLICATIONINSIGHTS_CONNECTION_STRING
if (!string.IsNullOrWhiteSpace(builder.Configuration["AzureMonitor:ConnectionString"]) ||
    !string.IsNullOrWhiteSpace(builder.Configuration["APPLICATIONINSIGHTS_CONNECTION_STRING"]))
{
    // Configure OpenTelemetry Resource for better attribution in Azure Monitor
    builder.Services
        .AddOpenTelemetry()
        .ConfigureResource(r => r.AddService(serviceName: builder.Environment.ApplicationName))
        .UseAzureMonitor();
    // Marker service for diagnostics/tests
    builder.Services.AddSingleton<Helpdesk.Server.Observability.IAzureMonitorTelemetry, Helpdesk.Server.Observability.AzureMonitorTelemetry>();
}

var app = builder.Build();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();


app.UseAntiforgery();

// Security headers (CSP, XFO, etc.)
app.UseSecurityHeaders();

// Enable rate limiting middleware
app.UseRateLimiter();

// AuthZ middleware
app.UseAuthentication();
app.UseAuthorization();

app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

// SignalR hubs
app.MapHub<NotificationsHub>("/hubs/notifications");

// Health endpoints
app.MapHealthChecks("/healthz/ready", new HealthCheckOptions
{
    Predicate = r => r.Tags.Contains("ready")
});
app.MapHealthChecks("/healthz/live", new HealthCheckOptions
{
    // No checks run; if the app can serve requests, it's alive
    Predicate = _ => false
});


// Apply EF Core migrations on startup to ensure schema is up to date
// Allow tests/environments to disable this to avoid race conditions with explicit migration calls.
var disableStartupMigrations = app.Services.GetRequiredService<IConfiguration>()
    .GetValue<bool>("DisableStartupMigrations");
if (!disableStartupMigrations)
{
    try
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        db.Database.Migrate();
    }
    catch
    {
        // Ignore startup DB init errors; readiness check will surface issues.
    }
}

// Identity seeding: ensure core roles and optional default admin user
try
{
    using var scope = app.Services.CreateScope();
    var sp = scope.ServiceProvider;
    var cfg = sp.GetRequiredService<IConfiguration>();
    var roleManager = sp.GetRequiredService<RoleManager<ApplicationRole>>();
    var userManager = sp.GetRequiredService<UserManager<ApplicationUser>>();
    var db = sp.GetRequiredService<ApplicationDbContext>();

    // Ensure roles exist
    var requiredRoles = new[]
    {
        Helpdesk.Shared.Auth.AppRoles.Admin,
        Helpdesk.Shared.Auth.AppRoles.Agent,
        Helpdesk.Shared.Auth.AppRoles.Customer,
        Helpdesk.Shared.Auth.AppRoles.AI
    };
    foreach (var r in requiredRoles)
    {
        if (!await roleManager.RoleExistsAsync(r))
        {
            await roleManager.CreateAsync(new ApplicationRole { Name = r });
        }
    }

    // Seed default admin
    var adminEmail = cfg["Identity:DefaultAdmin:Email"] ?? cfg["Identity__DefaultAdmin__Email"] ?? "admin@example.com";
    var adminPassword = cfg["Identity:DefaultAdmin:Password"] ?? cfg["Identity__DefaultAdmin__Password"] ?? "Admin!12345";
    var adminUser = await userManager.FindByEmailAsync(adminEmail);
    if (adminUser is null)
    {
        adminUser = new ApplicationUser { UserName = adminEmail, Email = adminEmail, EmailConfirmed = true };
        var create = await userManager.CreateAsync(adminUser, adminPassword);
        if (!create.Succeeded)
        {
            // Best effort: do not throw during startup if password policy blocks seeding
        }
    }
    if (adminUser is not null && !await userManager.IsInRoleAsync(adminUser, Helpdesk.Shared.Auth.AppRoles.Admin))
    {
        await userManager.AddToRoleAsync(adminUser, Helpdesk.Shared.Auth.AppRoles.Admin);
    }

    // Seed a sample AI agent user and profile (disabled by default) for development
    var aiEmail = cfg["Identity:DefaultAi:Email"] ?? cfg["Identity__DefaultAi__Email"] ?? "ai-agent@example.com";
    var aiUser = await userManager.FindByEmailAsync(aiEmail);
    if (aiUser is null)
    {
        aiUser = new ApplicationUser { UserName = aiEmail, Email = aiEmail, EmailConfirmed = true };
        // Create without password; not intended for interactive login
        await userManager.CreateAsync(aiUser);
        await userManager.AddToRoleAsync(aiUser, Helpdesk.Shared.Auth.AppRoles.AI);
    }

    // Ensure profile exists and is disabled by default
    if (!await db.AiAgentProfiles.AnyAsync(p => p.UserId == aiUser!.Id))
    {
        db.AiAgentProfiles.Add(new Helpdesk.Server.Data.AiAgentProfile
        {
            UserId = aiUser!.Id,
            Name = "AI Tier1 Bot",
            Description = "Default AI support agent (disabled)",
            IsEnabled = false,
            AvatarImageUrl = null,
            SystemPrompt = null
        });
        await db.SaveChangesAsync();
    }
}
catch
{
    // Non-fatal for app startup; tests can assert and expose misconfigurations.
}

// Minimal API endpoints for Ticketing (EPIC #4)
var api = app.MapGroup("/api");
// Ensure API endpoints are callable from server-side HttpClient without auth redirects
api.WithMetadata(new Microsoft.AspNetCore.Authorization.AllowAnonymousAttribute());
api.DisableAntiforgery();

// Antiforgery token helper endpoint (useful for integration tests and non-Blazor clients)
app.MapGet("/antiforgery/token", (Microsoft.AspNetCore.Antiforgery.IAntiforgery antiforgery, HttpContext ctx) =>
{
    var tokens = antiforgery.GetAndStoreTokens(ctx);
    return Results.Ok(new { token = tokens.RequestToken });
});

// Authentication endpoints (local auth)
app.MapGet("/auth/login", Helpdesk.Server.Auth.AuthEndpoints.LoginAsync);
app.MapPost("/auth/login", Helpdesk.Server.Auth.AuthEndpoints.LoginAsync);

app.MapPost("/auth/logout", Helpdesk.Server.Auth.AuthEndpoints.LogoutAsync)
    .RequireAuthorization();

app.MapGet("/auth/me", (ClaimsPrincipal user) =>
{
    if (user?.Identity?.IsAuthenticated == true)
    {
        var name = user.Identity!.Name ?? "(no name)";
        return Results.Ok(new { name });
    }
    return Results.Unauthorized();
}).RequireAuthorization();

// Notifications (Agent UI support)
// List notifications for a user (simple prototype – later secure via auth)
api.MapGet("/notifications", async (ApplicationDbContext db, Guid userId, bool unreadOnly = false, int page = 1, int pageSize = 50) =>
{
    if (page <= 0) page = 1;
    if (pageSize is < 1 or > 100) pageSize = 50;
    var q = db.Notifications.AsNoTracking().Where(n => n.RecipientUserId == userId);
    if (unreadOnly) q = q.Where(n => n.Unread);
    var items = await q
        .OrderByDescending(n => n.CreatedAt)
        .Skip((page - 1) * pageSize)
        .Take(pageSize)
        .Select(n => new { n.Id, n.RecipientUserId, n.Kind, n.Payload, n.Unread, n.CreatedAt })
        .ToListAsync();
    return Results.Ok(items);
});

// Mark a notification as read
api.MapPost("/notifications/{id:guid}/read", async (ApplicationDbContext db, Guid id, Guid userId) =>
{
    var n = await db.Notifications.FirstOrDefaultAsync(x => x.Id == id && x.RecipientUserId == userId);
    if (n is null) return Results.NotFound();
    if (n.Unread)
    {
        n.Unread = false;
        await db.SaveChangesAsync();
    }
    return Results.NoContent();
});

// Public: create a ticket anonymously using email to resolve CustomerAccount
api.MapPost("/public/tickets", async (ApplicationDbContext db, IAuditLogger audit, IRealtimeNotifier realtime, PublicTicketCreateRequest req) =>
{
    if (string.IsNullOrWhiteSpace(req.Title))
        return Results.ValidationProblem(new Dictionary<string, string[]> { [nameof(req.Title)] = ["Title is required."] });
    if (string.IsNullOrWhiteSpace(req.Email))
        return Results.ValidationProblem(new Dictionary<string, string[]> { [nameof(req.Email)] = ["Email is required."] });

    // Extract domain from email
    var at = req.Email.IndexOf('@');
    if (at <= 0 || at == req.Email.Length - 1)
        return Results.ValidationProblem(new Dictionary<string, string[]> { [nameof(req.Email)] = ["Invalid email address."] });
    var domain = req.Email[(at + 1)..].Trim().ToLowerInvariant();
    if (string.IsNullOrWhiteSpace(domain))
        return Results.ValidationProblem(new Dictionary<string, string[]> { [nameof(req.Email)] = ["Invalid email address."] });

    // Resolve customer account by domain mapping
    var account = await db.CustomerDomains
        .Join(db.CustomerAccounts, d => d.CustomerAccountId, a => a.Id, (d, a) => new { d.Domain, Account = a })
        .Where(x => x.Domain == domain)
        .Select(x => x.Account)
        .FirstOrDefaultAsync();
    // Back-compat: also check ExternalRef if any existing data uses it
    account ??= await db.CustomerAccounts.FirstOrDefaultAsync(a => a.ExternalRef != null && a.ExternalRef.ToLower() == domain);
    if (account is null)
    {
        // Auto-create customer account and domain when unknown domain
        account = new CustomerAccount { Name = domain, ExternalRef = domain, Status = "Active" };
        db.CustomerAccounts.Add(account);
        await db.SaveChangesAsync();
        db.CustomerDomains.Add(new CustomerDomain { CustomerAccountId = account.Id, Domain = domain });
        await db.SaveChangesAsync();
    }

    // Compute next ticket number per account
    var nextNumber = await db.Tickets
        .Where(t => t.CustomerAccountId == account.Id)
        .Select(t => (int?)t.Number)
        .MaxAsync() ?? 0;

    var ticket = new Ticket
    {
        CustomerAccountId = account.Id,
        Number = nextNumber + 1,
        Title = req.Title,
        Description = req.Description
    };
    db.Tickets.Add(ticket);

    if (!string.IsNullOrWhiteSpace(req.Description))
    {
        db.TicketMessages.Add(new TicketMessage
        {
            TicketId = ticket.Id,
            CustomerAccountId = account.Id,
            AuthorType = MessageAuthorType.Customer,
            Visibility = MessageVisibility.Public,
            Body = req.Description!
        });
    }

    await db.SaveChangesAsync();
    audit.Log("ticket.public.create", new { ticket.Id, ticket.Number, ticket.CustomerAccountId });
    try { await realtime.NotifyTicketUpdatedAsync(ticket.CustomerAccountId, $"Ticket #{ticket.Number} created"); } catch { /* non-fatal */ }
    return Results.Created($"/api/tickets/{ticket.Id}", new PublicTicketCreateResponse(ticket.Id, ticket.Number, ticket.CustomerAccountId, ticket.Title));
}).RequireRateLimiting("public-ticket");

// Admin: Customers CRUD and domain management
api.MapGet("/customers", async (ApplicationDbContext db, string? q, int page = 1, int pageSize = 50) =>
{
    if (page <= 0) page = 1;
    if (pageSize is < 1 or > 100) pageSize = 50;

    var query = db.CustomerAccounts.AsNoTracking().AsQueryable();
    if (!string.IsNullOrWhiteSpace(q))
    {
        var term = q.Trim();
        // Include domain matches to help Agent/KB customer combobox discoverability
        var matches = await db.CustomerDomains.AsNoTracking()
            .Where(d => d.Domain.Contains(term))
            .Select(d => d.CustomerAccountId)
            .Distinct()
            .ToArrayAsync();
        query = query.Where(a => a.Name.Contains(term)
            || (a.ExternalRef != null && a.ExternalRef.Contains(term))
            || matches.Contains(a.Id));
    }

    var accounts = await query
        .OrderByDescending(a => a.CreatedAt)
        .Skip((page - 1) * pageSize)
        .Take(pageSize)
        .Select(a => new { a.Id, a.Name, a.Status, a.CreatedAt })
        .ToListAsync();

    var ids = accounts.Select(a => a.Id).ToArray();
    var domains = await db.CustomerDomains.AsNoTracking()
        .Where(d => ids.Contains(d.CustomerAccountId))
        .GroupBy(d => d.CustomerAccountId)
        .Select(g => new { CustomerAccountId = g.Key, Domains = g.Select(d => d.Domain).ToArray() })
        .ToListAsync();

    var map = domains.ToDictionary(x => x.CustomerAccountId, x => x.Domains);
    var results = accounts
        .Select(a => new Helpdesk.Shared.Contracts.CustomerSummary(a.Id, a.Name, a.Status, map.TryGetValue(a.Id, out var list) ? list : Array.Empty<string>(), a.CreatedAt))
        .ToList();
    return Results.Ok(results);
});

// (Public KB categories are computed client-side on /public/kb from the articles list.)

api.MapPost("/customers", async (ApplicationDbContext db, IAuditLogger audit, Helpdesk.Shared.Contracts.CustomerCreateRequest req) =>
{
    if (string.IsNullOrWhiteSpace(req.Name))
        return Results.ValidationProblem(new Dictionary<string, string[]> { [nameof(req.Name)] = ["Name is required."] });
    var entity = new CustomerAccount { Name = req.Name.Trim(), Status = string.IsNullOrWhiteSpace(req.Status) ? "Active" : req.Status!.Trim() };
    db.CustomerAccounts.Add(entity);
    await db.SaveChangesAsync();
    audit.Log("customer.create", new { entity.Id, entity.Name });
    return Results.Created($"/api/customers/{entity.Id}", new Helpdesk.Shared.Contracts.CustomerSummary(entity.Id, entity.Name, entity.Status, Array.Empty<string>(), entity.CreatedAt));
});

api.MapPut("/customers/{id:guid}", async (ApplicationDbContext db, IAuditLogger audit, Guid id, Helpdesk.Shared.Contracts.CustomerUpdateRequest req) =>
{
    if (string.IsNullOrWhiteSpace(req.Name) || string.IsNullOrWhiteSpace(req.Status))
        return Results.ValidationProblem(new Dictionary<string, string[]> { [nameof(req.Name)] = ["Name and Status are required."] });
    var entity = await db.CustomerAccounts.FirstOrDefaultAsync(a => a.Id == id);
    if (entity is null) return Results.NotFound();
    entity.Name = req.Name.Trim();
    entity.Status = req.Status.Trim();
    await db.SaveChangesAsync();
    audit.Log("customer.update", new { entity.Id, entity.Name, entity.Status });
    var domains = await db.CustomerDomains.AsNoTracking().Where(d => d.CustomerAccountId == id).Select(d => d.Domain).ToArrayAsync();
    return Results.Ok(new Helpdesk.Shared.Contracts.CustomerSummary(entity.Id, entity.Name, entity.Status, domains, entity.CreatedAt));
});

api.MapDelete("/customers/{id:guid}", async (ApplicationDbContext db, IAuditLogger audit, Guid id) =>
{
    var hasTickets = await db.Tickets.AnyAsync(t => t.CustomerAccountId == id);
    if (hasTickets)
        return Results.Conflict(new ProblemDetails { Title = "Cannot delete customer with tickets" });
    var entity = await db.CustomerAccounts.FirstOrDefaultAsync(a => a.Id == id);
    if (entity is null) return Results.NotFound();
    db.CustomerAccounts.Remove(entity);
    await db.SaveChangesAsync();
    audit.Log("customer.delete", new { entity.Id, entity.Name });
    return Results.NoContent();
});

api.MapGet("/customers/{id:guid}/domains", async (ApplicationDbContext db, Guid id) =>
{
    var exists = await db.CustomerAccounts.AnyAsync(a => a.Id == id);
    if (!exists) return Results.NotFound();
    var list = await db.CustomerDomains.AsNoTracking()
        .Where(d => d.CustomerAccountId == id)
        .OrderBy(d => d.Domain)
        .Select(d => new Helpdesk.Shared.Contracts.CustomerDomainDto(d.Id, d.CustomerAccountId, d.Domain, d.CreatedAt))
        .ToListAsync();
    return Results.Ok(list);
});

api.MapPost("/customers/{id:guid}/domains", async (ApplicationDbContext db, IAuditLogger audit, Guid id, Helpdesk.Shared.Contracts.CustomerDomainCreateRequest req) =>
{
    if (string.IsNullOrWhiteSpace(req.Domain))
        return Results.ValidationProblem(new Dictionary<string, string[]> { [nameof(req.Domain)] = ["Domain is required."] });
    var account = await db.CustomerAccounts.FirstOrDefaultAsync(a => a.Id == id);
    if (account is null) return Results.NotFound();
    var domain = req.Domain.Trim().ToLowerInvariant();
    if (await db.CustomerDomains.AnyAsync(d => d.Domain == domain))
        return Results.Conflict(new ProblemDetails { Title = "Domain already exists" });
    var entity = new CustomerDomain { CustomerAccountId = id, Domain = domain };
    db.CustomerDomains.Add(entity);
    await db.SaveChangesAsync();
    audit.Log("customer.domain.add", new { entity.Id, entity.CustomerAccountId, entity.Domain });
    return Results.Created($"/api/customers/{id}/domains/{entity.Id}", new Helpdesk.Shared.Contracts.CustomerDomainDto(entity.Id, entity.CustomerAccountId, entity.Domain, entity.CreatedAt));
});

api.MapDelete("/customers/{id:guid}/domains/{domainId:guid}", async (ApplicationDbContext db, IAuditLogger audit, Guid id, Guid domainId) =>
{
    var entity = await db.CustomerDomains.FirstOrDefaultAsync(d => d.Id == domainId && d.CustomerAccountId == id);
    if (entity is null) return Results.NotFound();
    db.CustomerDomains.Remove(entity);
    await db.SaveChangesAsync();
    audit.Log("customer.domain.delete", new { entity.Id, entity.CustomerAccountId, entity.Domain });
    return Results.NoContent();
});

// Agent/Admin: list tickets (optionally by status or assignee). Always requires CustomerAccountId for scoping.
api.MapGet("/tickets", async (
    ApplicationDbContext db,
    Guid customerAccountId,
    string? status,
    string? assignee,
    string? priority,
    bool? unassigned,
    string? q,
    bool openOnly = false,
    int page = 1,
    int pageSize = 50) =>
{
    if (page <= 0) page = 1;
    if (pageSize is < 1 or > 100) pageSize = 50;

    var query = db.Tickets.AsNoTracking().Where(t => t.CustomerAccountId == customerAccountId);
    if (!string.IsNullOrWhiteSpace(status) && Enum.TryParse<TicketStatus>(status, true, out var st))
        query = query.Where(t => t.Status == st);
    if (!string.IsNullOrWhiteSpace(assignee) && Guid.TryParse(assignee, out var a))
        query = query.Where(t => t.AssignedToUserId == a);
    if (unassigned == true)
        query = query.Where(t => t.AssignedToUserId == null);
    if (openOnly)
        query = query.Where(t => t.Status != TicketStatus.Resolved && t.Status != TicketStatus.Closed);
    if (!string.IsNullOrWhiteSpace(priority) && Enum.TryParse<TicketPriority>(priority, true, out var pr))
        query = query.Where(t => t.Priority == pr);
    if (!string.IsNullOrWhiteSpace(q))
    {
        // Case-insensitive contains search over title/description
        var like = q.Trim().ToLower();
        query = query.Where(t =>
            (t.Title != null && EF.Functions.Like(t.Title.ToLower(), $"%{like}%")) ||
            (t.Description != null && EF.Functions.Like(t.Description.ToLower(), $"%{like}%"))
        );
    }

    var list = await query
        .OrderByDescending(t => t.UpdatedAt)
        .Skip((page - 1) * pageSize)
        .Take(pageSize)
        .Select(t => new TicketListItem(
            t.Id, t.Number, t.CustomerAccountId, t.Title, t.Status.ToString(), t.Priority.ToString(), t.CreatedAt, t.UpdatedAt))
        .ToListAsync();

    return Results.Ok(list);
});

// Agent/Admin: create a ticket
api.MapPost("/tickets", async (ApplicationDbContext db, IAuditLogger audit, IRealtimeNotifier realtime, TicketCreateRequest req) =>
{
    if (string.IsNullOrWhiteSpace(req.Title))
        return Results.ValidationProblem(new Dictionary<string, string[]> { [nameof(req.Title)] = ["Title is required."] });

    // Compute next ticket number per account
    var nextNumber = await db.Tickets
        .Where(t => t.CustomerAccountId == req.CustomerAccountId)
        .Select(t => (int?)t.Number)
        .MaxAsync() ?? 0;

    var priority = TicketPriority.Medium;
    if (!string.IsNullOrWhiteSpace(req.Priority) && !Enum.TryParse<TicketPriority>(req.Priority, true, out priority))
        return Results.ValidationProblem(new Dictionary<string, string[]> { [nameof(req.Priority)] = ["Invalid priority."] });

    var ticket = new Ticket
    {
        CustomerAccountId = req.CustomerAccountId,
        Number = nextNumber + 1,
        Title = req.Title.Trim(),
        Description = req.Description,
        Priority = priority,
        AssignedToUserId = req.AssignedToUserId
    };
    db.Tickets.Add(ticket);

    if (!string.IsNullOrWhiteSpace(req.Description))
    {
        db.TicketMessages.Add(new TicketMessage
        {
            TicketId = ticket.Id,
            CustomerAccountId = req.CustomerAccountId,
            AuthorType = MessageAuthorType.Agent,
            Visibility = MessageVisibility.Public,
            Body = req.Description!
        });
    }

    await db.SaveChangesAsync();
    audit.Log("ticket.create", new { ticket.Id, ticket.Number, ticket.CustomerAccountId });
    try { await realtime.NotifyTicketUpdatedAsync(ticket.CustomerAccountId, $"Ticket #{ticket.Number} created"); } catch { /* non-fatal */ }
    return Results.Created($"/api/tickets/{ticket.Id}", new TicketCreateResponse(ticket.Id, ticket.Number, ticket.CustomerAccountId, ticket.Title, ticket.Status.ToString(), ticket.Priority.ToString()));
});

// Knowledge Base (EPIC #6)
// List/search articles. When customerAccountId is provided, include both account-specific and global (CustomerAccountId == null).
api.MapGet("/kb/articles", async (
    ApplicationDbContext db,
    Guid? customerAccountId,
    string? q,
    string? category,
    string? tags,
    bool publishedOnly = false,
    int page = 1,
    int pageSize = 50) =>
{
    if (page <= 0) page = 1;
    if (pageSize is < 1 or > 100) pageSize = 50;

    var query = db.KnowledgeArticles.AsNoTracking().AsQueryable();

    if (customerAccountId is Guid accId)
        query = query.Where(a => a.CustomerAccountId == null || a.CustomerAccountId == accId);
    else
        query = query.Where(a => a.CustomerAccountId == null);

    if (publishedOnly)
        query = query.Where(a => a.Published);

    if (!string.IsNullOrWhiteSpace(q))
    {
        // Case-insensitive contains search over title/content
        var like = q.Trim().ToLower();
        query = query.Where(a =>
            (a.Title != null && EF.Functions.Like(a.Title.ToLower(), $"%{like}%")) ||
            (a.Content != null && EF.Functions.Like(a.Content.ToLower(), $"%{like}%"))
        );
    }

    if (!string.IsNullOrWhiteSpace(category))
    {
        var cat = category.Trim().ToLower();
        query = query.Where(a => a.Category != null && a.Category.ToLower() == cat);
    }

    if (!string.IsNullOrWhiteSpace(tags))
    {
        var tagSet = tags.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(t => t.ToLowerInvariant())
            .ToArray();
        if (tagSet.Length > 0)
        {
            query = query.Where(a => a.Tags != null && tagSet.Any(t => ("," + a.Tags!.ToLower() + ",").Contains("," + t + ",")));
        }
    }

    var results = await query
        .OrderByDescending(a => a.UpdatedAt)
        .Skip((page - 1) * pageSize)
        .Take(pageSize)
        .Select(a => new KnowledgeArticleDto(a.Id, a.CustomerAccountId, a.Title, a.Content, a.Category, a.Tags, a.Published, a.CreatedAt, a.UpdatedAt))
        .ToListAsync();

    return Results.Ok(results);
});

// Knowledge Base: lightweight search results with snippets and URLs for AI citations (RAG)
api.MapGet("/kb/search", async (
    Helpdesk.Server.Knowledge.IKnowledgeSearchService search,
    Guid? customerAccountId,
    string q,
    string? tags,
    bool publishedOnly = true,
    int max = 5,
    CancellationToken ct = default) =>
{
    var results = await search.SearchAsync(customerAccountId, q, tags, publishedOnly, max, ct);
    return Results.Ok(results);
});


// Get one article by id (enforces account scope for account-specific articles)
api.MapGet("/kb/articles/{id:guid}", async (ApplicationDbContext db, Guid id, Guid? customerAccountId) =>
{
    var a = await db.KnowledgeArticles.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
    if (a is null) return Results.NotFound();
    if (a.CustomerAccountId is Guid acc && customerAccountId != acc) return Results.Forbid();
    var dto = new KnowledgeArticleDto(a.Id, a.CustomerAccountId, a.Title, a.Content, a.Category, a.Tags, a.Published, a.CreatedAt, a.UpdatedAt);
    return Results.Ok(dto);
});

// Create an article
api.MapPost("/kb/articles", async (ApplicationDbContext db, IAuditLogger audit, KnowledgeArticleCreateRequest req) =>
{
    if (string.IsNullOrWhiteSpace(req.Title))
        return Results.ValidationProblem(new Dictionary<string, string[]> { [nameof(req.Title)] = ["Title is required."] });
    if (string.IsNullOrWhiteSpace(req.Content))
        return Results.ValidationProblem(new Dictionary<string, string[]> { [nameof(req.Content)] = ["Content is required."] });

    var entity = new KnowledgeArticle
    {
        CustomerAccountId = req.CustomerAccountId,
        Title = req.Title.Trim(),
        Content = req.Content,
        Category = string.IsNullOrWhiteSpace(req.Category) ? null : req.Category.Trim(),
        Tags = string.IsNullOrWhiteSpace(req.Tags) ? null : string.Join(',', req.Tags.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)),
        Published = req.Published,
        UpdatedAt = DateTime.UtcNow
    };
    db.KnowledgeArticles.Add(entity);
    await db.SaveChangesAsync();
    audit.Log("kb.article.create", new { entity.Id, entity.CustomerAccountId });
    var dto = new KnowledgeArticleDto(entity.Id, entity.CustomerAccountId, entity.Title, entity.Content, entity.Category, entity.Tags, entity.Published, entity.CreatedAt, entity.UpdatedAt);
    return Results.Created($"/api/kb/articles/{entity.Id}", dto);
});

// Update an article
api.MapPut("/kb/articles/{id:guid}", async (ApplicationDbContext db, IAuditLogger audit, Guid id, KnowledgeArticleUpdateRequest req) =>
{
    var entity = await db.KnowledgeArticles.FirstOrDefaultAsync(a => a.Id == id);
    if (entity is null) return Results.NotFound();
    if (entity.CustomerAccountId is Guid acc && req.CustomerAccountId != null && req.CustomerAccountId != acc) return Results.Forbid();

    if (req.Title is string title && !string.IsNullOrWhiteSpace(title)) entity.Title = title.Trim();
    if (req.Content is string content && !string.IsNullOrWhiteSpace(content)) entity.Content = content;
    if (req.Category is string c) entity.Category = string.IsNullOrWhiteSpace(c) ? null : c.Trim();
    if (req.Tags is string tagsStr)
    {
        entity.Tags = string.IsNullOrWhiteSpace(tagsStr) ? null : string.Join(',', tagsStr.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
    }
    if (req.Published is bool pub) entity.Published = pub;
    entity.UpdatedAt = DateTime.UtcNow;
    await db.SaveChangesAsync();
    audit.Log("kb.article.update", new { entity.Id, entity.CustomerAccountId });
    var dto = new KnowledgeArticleDto(entity.Id, entity.CustomerAccountId, entity.Title, entity.Content, entity.Category, entity.Tags, entity.Published, entity.CreatedAt, entity.UpdatedAt);
    return Results.Ok(dto);
});

// Delete an article
api.MapDelete("/kb/articles/{id:guid}", async (ApplicationDbContext db, IAuditLogger audit, Guid id, Guid? customerAccountId) =>
{
    var entity = await db.KnowledgeArticles.FirstOrDefaultAsync(a => a.Id == id);
    if (entity is null) return Results.NotFound();
    if (entity.CustomerAccountId is Guid acc && customerAccountId != acc) return Results.Forbid();
    db.KnowledgeArticles.Remove(entity);
    await db.SaveChangesAsync();
    audit.Log("kb.article.delete", new { entity.Id, entity.CustomerAccountId });
    return Results.NoContent();
});

// Agent/Admin: get ticket detail
api.MapGet("/tickets/{id:guid}", async (ApplicationDbContext db, Guid id, Guid customerAccountId) =>
{
    var t = await db.Tickets.AsNoTracking()
        .Where(x => x.Id == id && x.CustomerAccountId == customerAccountId)
        .Select(t => new TicketDetail(
            t.Id,
            t.Number,
            t.CustomerAccountId,
            t.Title,
            t.Description,
            t.Status.ToString(),
            t.Priority.ToString(),
            t.AssignedToUserId,
            t.CreatedAt,
            t.UpdatedAt,
            Enumerable.Empty<TicketMessageDto>(),
            Enumerable.Empty<string>()))
        .FirstOrDefaultAsync();
    if (t is null) return Results.NotFound();

    var messages = await db.TicketMessages.AsNoTracking()
        .Where(m => m.TicketId == id && m.CustomerAccountId == customerAccountId)
        .OrderBy(m => m.CreatedAt)
        .Select(m => new TicketMessageDto(m.Id, m.TicketId, m.CustomerAccountId, m.AuthorType.ToString(), m.Visibility.ToString(), m.Body, m.CreatedAt))
        .ToListAsync();

    var tagNames = await db.TicketTags.AsNoTracking()
        .Where(tt => tt.TicketId == id && tt.CustomerAccountId == customerAccountId)
        .Join(db.Tags.AsNoTracking(), tt => tt.TagId, tag => tag.Id, (tt, tag) => tag.Name)
        .ToListAsync();

    var detail = t with { Messages = messages, Tags = tagNames };
    return Results.Ok(detail);
});

// Agent/Admin: update ticket fields (title, description, status, priority, assignee)
api.MapPut("/tickets/{id:guid}", async (ApplicationDbContext db, IRealtimeNotifier realtime, Guid id, TicketUpdateRequest req) =>
{
    var ticket = await db.Tickets.FirstOrDefaultAsync(t => t.Id == id);
    if (ticket is null) return Results.NotFound();
    if (ticket.CustomerAccountId != req.CustomerAccountId) return Results.Forbid();

    var previousAssignee = ticket.AssignedToUserId;

    if (req.Title is string title && !string.IsNullOrWhiteSpace(title)) ticket.Title = title.Trim();
    if (req.Description is string desc) ticket.Description = string.IsNullOrWhiteSpace(desc) ? null : desc;
    if (req.Status is string status)
    {
        if (string.IsNullOrWhiteSpace(status) || !Enum.TryParse<TicketStatus>(status, true, out var st))
            return Results.ValidationProblem(new Dictionary<string, string[]> { [nameof(req.Status)] = ["Invalid status."] });
        ticket.Status = st;
    }
    if (req.Priority is string prio)
    {
        if (string.IsNullOrWhiteSpace(prio) || !Enum.TryParse<TicketPriority>(prio, true, out var p))
            return Results.ValidationProblem(new Dictionary<string, string[]> { [nameof(req.Priority)] = ["Invalid priority."] });
        ticket.Priority = p;
    }
    if (req.AssignedToUserId is Guid assignee) ticket.AssignedToUserId = assignee;

    ticket.UpdatedAt = DateTime.UtcNow;
    await db.SaveChangesAsync();

    // Real-time broadcast to account
    try { await realtime.NotifyTicketUpdatedAsync(ticket.CustomerAccountId, $"Ticket #{ticket.Number} updated"); } catch { /* non-fatal */ }

    // If assignment changed and set, create a DB notification and ping assignee
    if (req.AssignedToUserId is Guid newAssignee && newAssignee != previousAssignee)
    {
        try
        {
            db.Notifications.Add(new Notification
            {
                RecipientUserId = newAssignee,
                Kind = "ticket.assigned",
                Payload = $"Ticket #{ticket.Number} assigned"
            });
            await db.SaveChangesAsync();
        }
        catch { /* non-fatal */ }
        try { await realtime.NotifyTicketAssignedAsync(newAssignee, $"Ticket #{ticket.Number} assigned to you"); } catch { /* non-fatal */ }
    }
    return Results.NoContent();
});

// Agent/Admin: add message to ticket (public/internal)
api.MapPost("/tickets/{id:guid}/messages", async (ApplicationDbContext db, IRealtimeNotifier realtime, IAuditLogger audit, HttpContext http, Guid id, AddMessageRequest req) =>
{
    var ticket = await db.Tickets.FirstOrDefaultAsync(t => t.Id == id);
    if (ticket is null) return Results.NotFound();
    if (ticket.CustomerAccountId != req.CustomerAccountId) return Results.Forbid();

    if (string.IsNullOrWhiteSpace(req.Body))
        return Results.ValidationProblem(new Dictionary<string, string[]> { [nameof(req.Body)] = ["Body is required."] });

    if (!Enum.TryParse<MessageVisibility>(req.Visibility, true, out var vis)) vis = MessageVisibility.Public;
    if (!Enum.TryParse<MessageAuthorType>(req.AuthorType, true, out var author)) author = MessageAuthorType.Agent;

    // Resolve author user id from authenticated principal if available
    Guid? authorUserId = null;
    var userIdStr = http?.User?.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value
        ?? http?.User?.FindFirst("sub")?.Value;
    if (Guid.TryParse(userIdStr, out var parsed)) authorUserId = parsed;

    var msg = new TicketMessage
    {
        TicketId = ticket.Id,
        CustomerAccountId = ticket.CustomerAccountId,
        AuthorUserId = authorUserId,
        AuthorType = author,
        Visibility = vis,
        Body = req.Body
    };
    db.TicketMessages.Add(msg);
    ticket.UpdatedAt = DateTime.UtcNow;
    await db.SaveChangesAsync();
    audit.Log("ticket.message.add", new { ticket.Id, ticket.Number, ticket.CustomerAccountId, AuthorType = author.ToString(), Visibility = vis.ToString(), BodyLength = req.Body?.Length ?? 0 });
    try { await realtime.NotifyTicketUpdatedAsync(ticket.CustomerAccountId, $"Ticket #{ticket.Number} message added"); } catch { /* non-fatal */ }
    return Results.Created($"/api/tickets/{id}", new TicketMessageDto(msg.Id, msg.TicketId, msg.CustomerAccountId, msg.AuthorType.ToString(), msg.Visibility.ToString(), msg.Body, msg.CreatedAt));
});

// Attachments (EPIC #5)
// Upload an attachment for a ticket (multipart/form-data with file field named "file")
api.MapPost("/tickets/{id:guid}/attachments", async (
    HttpRequest request,
    ApplicationDbContext db,
    IAttachmentStorage storage,
    Microsoft.Extensions.Options.IOptions<AttachmentUploadOptions> uploadOptions,
    IRealtimeNotifier realtime,
    Guid id) =>
{
    if (!request.HasFormContentType)
        return Results.Problem(title: "Expected multipart/form-data", statusCode: StatusCodes.Status400BadRequest);

    var form = await request.ReadFormAsync();
    var file = form.Files.GetFile("file");
    if (file is null || file.Length == 0) return Results.ValidationProblem(new Dictionary<string, string[]> { ["file"] = ["File is required."] });
    if (!Guid.TryParse(form["customerAccountId"], out var customerAccountId))
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["customerAccountId"] = ["customerAccountId is required."] });

    var ticket = await db.Tickets.FirstOrDefaultAsync(t => t.Id == id);
    if (ticket is null) return Results.NotFound();
    if (ticket.CustomerAccountId != customerAccountId) return Results.Forbid();

    var opts = uploadOptions.Value;

    // Size validation
    var maxAllowed = opts.MaxFileSizeBytes <= 0 ? 10 * 1024 * 1024 : opts.MaxFileSizeBytes;
    if (file.Length > maxAllowed)
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["file"] = [$"File exceeds {maxAllowed} bytes limit."] });

    // Content type and extension validation (if configured)
    var contentType = string.IsNullOrWhiteSpace(file.ContentType) ? "application/octet-stream" : file.ContentType;
    if (opts.AllowedContentTypes is { Length: > 0 } && !opts.AllowedContentTypes.Contains(contentType, StringComparer.OrdinalIgnoreCase))
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["file"] = ["Content type not allowed."] });

    var ext = Path.GetExtension(file.FileName) ?? string.Empty;
    if (opts.AllowedExtensions is { Length: > 0 } && !opts.AllowedExtensions.Contains(ext, StringComparer.OrdinalIgnoreCase))
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["file"] = ["File extension not allowed."] });

    await using var stream = file.OpenReadStream();
    var blobUri = await storage.UploadAsync(ticket.CustomerAccountId, ticket.Id, file.FileName, file.ContentType, stream, request.HttpContext.RequestAborted);

    var entity = new Attachment
    {
        CustomerAccountId = ticket.CustomerAccountId,
        TicketId = ticket.Id,
        FileName = file.FileName,
        ContentType = file.ContentType,
        BlobUri = blobUri,
        Size = file.Length
    };
    db.Attachments.Add(entity);
    ticket.UpdatedAt = DateTime.UtcNow;
    await db.SaveChangesAsync();
    try { await realtime.NotifyTicketUpdatedAsync(ticket.CustomerAccountId, $"Ticket #{ticket.Number} attachment uploaded"); } catch { /* non-fatal */ }

    var dto = new AttachmentDto(entity.Id, entity.TicketId, entity.CustomerAccountId, entity.FileName, entity.ContentType, entity.BlobUri, entity.Size, entity.CreatedAt);
    return Results.Created($"/api/tickets/{ticket.Id}/attachments/{entity.Id}", dto);
});

// List attachments for a ticket
api.MapGet("/tickets/{id:guid}/attachments", async (ApplicationDbContext db, Guid id, Guid customerAccountId) =>
{
    var exists = await db.Tickets.AnyAsync(t => t.Id == id && t.CustomerAccountId == customerAccountId);
    if (!exists) return Results.NotFound();
    var list = await db.Attachments.AsNoTracking()
        .Where(a => a.TicketId == id && a.CustomerAccountId == customerAccountId)
        .OrderBy(a => a.CreatedAt)
        .Select(a => new AttachmentDto(a.Id, a.TicketId, a.CustomerAccountId, a.FileName, a.ContentType, a.BlobUri, a.Size, a.CreatedAt))
        .ToListAsync();
    return Results.Ok(list);
});

// Environment Catalog (EPIC #7)
// Create an environment item with optional secrets (secrets are encrypted at rest)
api.MapPost("/env/items", async (ApplicationDbContext db, IEnvironmentSecretProtector protector, EnvironmentItemCreateRequest req) =>
{
    if (string.IsNullOrWhiteSpace(req.Name))
        return Results.ValidationProblem(new Dictionary<string, string[]> { [nameof(req.Name)] = ["Name is required."] });
    if (string.IsNullOrWhiteSpace(req.Kind))
        return Results.ValidationProblem(new Dictionary<string, string[]> { [nameof(req.Kind)] = ["Kind is required."] });

    var item = new EnvironmentItem
    {
        CustomerAccountId = req.CustomerAccountId,
        Name = req.Name.Trim(),
        Kind = req.Kind.Trim(),
        Properties = string.IsNullOrWhiteSpace(req.Properties) ? null : req.Properties
    };
    db.EnvironmentItems.Add(item);
    if (req.Secrets is { Count: > 0 })
    {
        foreach (var kvp in req.Secrets)
        {
            if (string.IsNullOrWhiteSpace(kvp.Key) || string.IsNullOrEmpty(kvp.Value)) continue;
            db.EnvironmentSecrets.Add(new EnvironmentSecret
            {
                CustomerAccountId = req.CustomerAccountId,
                EnvironmentItemId = item.Id,
                Key = kvp.Key.Trim(),
                EncryptedValue = protector.Protect(kvp.Value)
            });
        }
    }
    await db.SaveChangesAsync();
    var dto = new EnvironmentItemDto(item.Id, item.CustomerAccountId, item.Name, item.Kind, item.Properties, Array.Empty<string>(), item.CreatedAt);
    return Results.Created($"/api/env/items/{item.Id}", dto);
});

// List environment items for an account (names/kinds only + presence of secret keys)
api.MapGet("/env/items", async (ApplicationDbContext db, Guid customerAccountId, string? kind, string? q, int page = 1, int pageSize = 50) =>
{
    if (page <= 0) page = 1;
    if (pageSize is < 1 or > 100) pageSize = 50;

    var query = db.EnvironmentItems.AsNoTracking().Where(e => e.CustomerAccountId == customerAccountId);
    if (!string.IsNullOrWhiteSpace(kind)) query = query.Where(e => e.Kind == kind);
    if (!string.IsNullOrWhiteSpace(q))
    {
        var like = q.Trim();
        query = query.Where(e => e.Name.Contains(like) || (e.Properties != null && e.Properties.Contains(like)));
    }

    var items = await query
        .OrderBy(e => e.Name)
        .Skip((page - 1) * pageSize)
        .Take(pageSize)
        .Select(e => new EnvironmentItemDto(
            e.Id,
            e.CustomerAccountId,
            e.Name,
            e.Kind,
            e.Properties,
            Array.Empty<string>(),
            e.CreatedAt))
        .ToListAsync();

    // Populate secret keys in a second query (avoid heavy joins)
    var ids = items.Select(i => i.Id).ToArray();
    var keyMap = await db.EnvironmentSecrets.AsNoTracking()
        .Where(s => ids.Contains(s.EnvironmentItemId))
        .GroupBy(s => s.EnvironmentItemId)
        .Select(g => new { Id = g.Key, Keys = g.Select(s => s.Key).ToList() })
        .ToListAsync();
    var dict = keyMap.ToDictionary(x => x.Id, x => (IReadOnlyList<string>)x.Keys);
    var itemsWithKeys = items.Select(i => i with { SecretKeys = dict.TryGetValue(i.Id, out var k) ? k : Array.Empty<string>() });
    return Results.Ok(itemsWithKeys);
});

// Get one environment item (do not reveal secret values; only keys)
api.MapGet("/env/items/{id:guid}", async (ApplicationDbContext db, Guid id, Guid customerAccountId) =>
{
    var e = await db.EnvironmentItems.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.CustomerAccountId == customerAccountId);
    if (e is null) return Results.NotFound();
    var keys = await db.EnvironmentSecrets.AsNoTracking()
        .Where(s => s.EnvironmentItemId == id && s.CustomerAccountId == customerAccountId)
        .Select(s => s.Key)
        .ToListAsync();
    var dto = new EnvironmentItemDto(e.Id, e.CustomerAccountId, e.Name, e.Kind, e.Properties, keys, e.CreatedAt);
    return Results.Ok(dto);
});

// Update core fields (no secret updates here)
api.MapPut("/env/items/{id:guid}", async (ApplicationDbContext db, Guid id, Guid customerAccountId, EnvironmentItemUpdateRequest req) =>
{
    var e = await db.EnvironmentItems.FirstOrDefaultAsync(x => x.Id == id && x.CustomerAccountId == customerAccountId);
    if (e is null) return Results.NotFound();
    if (req.Name is string name && !string.IsNullOrWhiteSpace(name)) e.Name = name.Trim();
    if (req.Kind is string kind && !string.IsNullOrWhiteSpace(kind)) e.Kind = kind.Trim();
    if (req.Properties is string props) e.Properties = string.IsNullOrWhiteSpace(props) ? null : props;
    await db.SaveChangesAsync();
    return Results.NoContent();
});

// Delete an environment item (and cascade delete its secrets and links)
api.MapDelete("/env/items/{id:guid}", async (ApplicationDbContext db, Guid id, Guid customerAccountId) =>
{
    var e = await db.EnvironmentItems.FirstOrDefaultAsync(x => x.Id == id && x.CustomerAccountId == customerAccountId);
    if (e is null) return Results.NotFound();
    db.EnvironmentItems.Remove(e);
    await db.SaveChangesAsync();
    return Results.NoContent();
});

// Upsert a secret value; never returns plaintext in response
api.MapPost("/env/items/{id:guid}/secrets", async (ApplicationDbContext db, IEnvironmentSecretProtector protector, IAuditLogger audit, Guid id, Guid customerAccountId, EnvironmentSecretSetRequest req) =>
{
    if (string.IsNullOrWhiteSpace(req.Key) || string.IsNullOrEmpty(req.Value))
        return Results.ValidationProblem(new Dictionary<string, string[]> { [nameof(req.Key)] = ["Key and Value are required."] });
    var exists = await db.EnvironmentItems.AnyAsync(x => x.Id == id && x.CustomerAccountId == customerAccountId);
    if (!exists) return Results.NotFound();

    var entity = await db.EnvironmentSecrets.FirstOrDefaultAsync(s => s.EnvironmentItemId == id && s.CustomerAccountId == customerAccountId && s.Key == req.Key);
    if (entity is null)
    {
        entity = new EnvironmentSecret
        {
            CustomerAccountId = customerAccountId,
            EnvironmentItemId = id,
            Key = req.Key.Trim(),
            EncryptedValue = protector.Protect(req.Value)
        };
        db.EnvironmentSecrets.Add(entity);
    }
    else
    {
        entity.EncryptedValue = protector.Protect(req.Value);
    }
    await db.SaveChangesAsync();
    audit.Log("env.secret.set", new { EnvironmentItemId = id, customerAccountId, req.Key });
    return Results.NoContent();
});

// Delete a secret key from an environment item
api.MapDelete("/env/items/{id:guid}/secrets/{key}", async (ApplicationDbContext db, IAuditLogger audit, Guid id, Guid customerAccountId, string key) =>
{
    var secret = await db.EnvironmentSecrets.FirstOrDefaultAsync(s => s.EnvironmentItemId == id && s.CustomerAccountId == customerAccountId && s.Key == key);
    if (secret is null) return Results.NotFound();
    db.EnvironmentSecrets.Remove(secret);
    await db.SaveChangesAsync();
    audit.Log("env.secret.delete", new { EnvironmentItemId = id, customerAccountId, Key = key });
    return Results.NoContent();
});

// Link an environment item to a ticket
api.MapPost("/tickets/{id:guid}/env-items", async (ApplicationDbContext db, Guid id, TicketEnvironmentLinkRequest req) =>
{
    var ticket = await db.Tickets.AsNoTracking().FirstOrDefaultAsync(t => t.Id == id);
    if (ticket is null) return Results.NotFound();
    if (ticket.CustomerAccountId != req.CustomerAccountId) return Results.Forbid();
    var env = await db.EnvironmentItems.AsNoTracking().FirstOrDefaultAsync(e => e.Id == req.EnvironmentItemId && e.CustomerAccountId == req.CustomerAccountId);
    if (env is null) return Results.NotFound();
    var link = await db.TicketEnvironmentItems.FindAsync(req.CustomerAccountId, id, req.EnvironmentItemId);
    if (link is null)
    {
        db.TicketEnvironmentItems.Add(new TicketEnvironmentItem { CustomerAccountId = req.CustomerAccountId, TicketId = id, EnvironmentItemId = req.EnvironmentItemId });
        var t = await db.Tickets.FirstAsync(t => t.Id == id);
        t.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
    }
    return Results.NoContent();
});

// List linked environment items for a ticket
api.MapGet("/tickets/{id:guid}/env-items", async (ApplicationDbContext db, Guid id, Guid customerAccountId) =>
{
    var exists = await db.Tickets.AnyAsync(t => t.Id == id && t.CustomerAccountId == customerAccountId);
    if (!exists) return Results.NotFound();
    var list = await db.TicketEnvironmentItems.AsNoTracking()
        .Where(l => l.TicketId == id && l.CustomerAccountId == customerAccountId)
        .Join(db.EnvironmentItems.AsNoTracking(), l => l.EnvironmentItemId, e => e.Id, (l, e) => e)
        .OrderBy(e => e.Name)
        .Select(e => new EnvironmentItemSummary(e.Id, e.Name, e.Kind))
        .ToListAsync();
    return Results.Ok(list);
});

// Admin Settings (store configuration items in DB; values encrypted at rest)
api.MapGet("/settings", async (ApplicationDbContext db) =>
{
    var list = await db.AppSettings.AsNoTracking()
        .OrderBy(s => s.Key)
        .Select(s => new Helpdesk.Shared.Contracts.SettingSummary(s.Key, s.CreatedAt, s.UpdatedAt))
        .ToListAsync();
    return Results.Ok(list);
});

api.MapPost("/settings", async (ApplicationDbContext db, IEnvironmentSecretProtector protector, IAuditLogger audit, Helpdesk.Shared.Contracts.SettingSetRequest req) =>
{
    if (string.IsNullOrWhiteSpace(req.Key) || req.Value is null)
        return Results.ValidationProblem(new Dictionary<string, string[]> { [nameof(req.Key)] = ["Key and Value are required."] });

    var key = req.Key.Trim();
    var entity = await db.AppSettings.FirstOrDefaultAsync(s => s.Key == key);
    if (entity is null)
    {
        entity = new AppSetting { Key = key, EncryptedValue = protector.Protect(req.Value) };
        db.AppSettings.Add(entity);
    }
    else
    {
        entity.EncryptedValue = protector.Protect(req.Value);
        entity.UpdatedAt = DateTime.UtcNow;
    }
    await db.SaveChangesAsync();
    audit.Log("settings.set", new { Key = key });
    return Results.NoContent();
});

// Admin: Users (list, invite, set roles)
api.MapGet("/users", async (ApplicationDbContext db, UserManager<ApplicationUser> userManager, string? q) =>
{
    // Support optional server-side search to avoid loading all users in the UI.
    var query = db.Users.AsNoTracking().AsQueryable();
    if (!string.IsNullOrWhiteSpace(q))
    {
        var term = q.Trim().ToLowerInvariant();
        Guid parsed;
        var hasGuid = Guid.TryParse(q, out parsed);
        query = query.Where(u =>
            (hasGuid && u.Id == parsed) ||
            (u.Email != null && u.Email.ToLower().Contains(term)) ||
            (u.UserName != null && u.UserName.ToLower().Contains(term)));
    }

    var users = await query
        .OrderBy(u => u.Email)
        .Select(u => new { u.Id, u.Email, u.UserName })
        .ToListAsync();

    var results = new List<Helpdesk.Shared.Contracts.UserSummary>(users.Count);
    foreach (var u in users)
    {
        var user = await userManager.FindByIdAsync(u.Id.ToString());
        var roles = user is null ? Array.Empty<string>() : (await userManager.GetRolesAsync(user)).ToArray();
        results.Add(new Helpdesk.Shared.Contracts.UserSummary(u.Id, u.Email, u.UserName, roles, DateTime.UtcNow));
    }
    return Results.Ok(results);
});

api.MapPost("/users/invite", async (UserManager<ApplicationUser> userManager, RoleManager<ApplicationRole> roleManager, Helpdesk.Server.Notifications.IEmailSender emailSender, IAuditLogger audit, Helpdesk.Shared.Contracts.UserInviteRequest req) =>
{
    if (string.IsNullOrWhiteSpace(req.Email))
    {
        audit.Log("user.invite.failed", new { Email = req.Email, Reason = "missing_email" });
        return Results.ValidationProblem(new Dictionary<string, string[]> { [nameof(req.Email)] = ["Email is required."] });
    }

    var email = req.Email.Trim();
    var existing = await userManager.FindByEmailAsync(email);
    if (existing is not null)
    {
        audit.Log("user.invite.failed", new { Email = email, Reason = "exists" });
        return Results.Conflict(new ProblemDetails { Title = "User already exists", Detail = $"A user with email '{email}' already exists." });
    }

    var user = new ApplicationUser { Email = email, UserName = email, EmailConfirmed = false };
    var pwd = $"Tmp!{Guid.NewGuid():N}";
    var create = await userManager.CreateAsync(user, pwd);
    if (!create.Succeeded)
    {
        audit.Log("user.invite.failed", new { Email = email, Reason = "create_failed", Errors = create.Errors.Select(e => e.Code).ToArray() });
        return Results.BadRequest(new ProblemDetails { Title = "Failed to create user", Detail = string.Join("; ", create.Errors.Select(e => e.Description)) });
    }

    // Assign roles (only allow known roles Agent/Admin)
    var roles = (req.Roles ?? Array.Empty<string>())
        .Where(r => string.Equals(r, Helpdesk.Shared.Auth.AppRoles.Agent, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(r, Helpdesk.Shared.Auth.AppRoles.Admin, StringComparison.OrdinalIgnoreCase))
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .ToArray();

    foreach (var r in roles)
    {
        if (!await roleManager.RoleExistsAsync(r))
        {
            await roleManager.CreateAsync(new ApplicationRole { Name = r });
        }
    }
    if (roles.Length > 0)
    {
        await userManager.AddToRolesAsync(user, roles);
    }

    // Send invite email if configured (Noop otherwise)
    try
    {
        await emailSender.SendAsync(new Helpdesk.Server.Notifications.EmailMessage(
            To: email,
            Subject: "You're invited to the Helpdesk",
            TextBody: $"You have been invited to the Helpdesk. Your temporary password is: {pwd}\nPlease sign in and change your password.")
        );
    }
    catch { /* ignore email errors */ }

    audit.Log("user.invite", new { user.Id, Email = email, Roles = roles });
    return Results.Created($"/api/users/{user.Id}", new Helpdesk.Shared.Contracts.UserInviteResponse(user.Id, email, roles, pwd));
});

api.MapPost("/users/{id:guid}/roles", async (Guid id, UserManager<ApplicationUser> userManager, RoleManager<ApplicationRole> roleManager, IAuditLogger audit, Helpdesk.Shared.Contracts.UserRolesUpdateRequest req) =>
{
    var user = await userManager.FindByIdAsync(id.ToString());
    if (user is null) return Results.NotFound();

    var desired = (req.Roles ?? Array.Empty<string>())
        .Where(r => string.Equals(r, Helpdesk.Shared.Auth.AppRoles.Agent, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(r, Helpdesk.Shared.Auth.AppRoles.Admin, StringComparison.OrdinalIgnoreCase))
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .ToArray();

    foreach (var r in desired)
    {
        if (!await roleManager.RoleExistsAsync(r))
            await roleManager.CreateAsync(new ApplicationRole { Name = r });
    }

    var current = (await userManager.GetRolesAsync(user)).ToArray();
    var toAdd = desired.Except(current, StringComparer.OrdinalIgnoreCase).ToArray();
    var toRemove = current.Where(r => r.Equals(Helpdesk.Shared.Auth.AppRoles.Agent, StringComparison.OrdinalIgnoreCase) || r.Equals(Helpdesk.Shared.Auth.AppRoles.Admin, StringComparison.OrdinalIgnoreCase))
                         .Except(desired, StringComparer.OrdinalIgnoreCase)
                         .ToArray();

    if (toAdd.Length > 0) await userManager.AddToRolesAsync(user, toAdd);
    if (toRemove.Length > 0) await userManager.RemoveFromRolesAsync(user, toRemove);

    var updated = (await userManager.GetRolesAsync(user)).ToArray();
    audit.Log("user.roles.update", new { UserId = user.Id, Added = toAdd, Removed = toRemove, Current = updated });
    return Results.Ok(new Helpdesk.Shared.Contracts.UserSummary(user.Id, user.Email, user.UserName, updated, DateTime.UtcNow));
});

api.MapPost("/users/{id:guid}/password", async (Guid id, UserManager<ApplicationUser> userManager, IAuditLogger audit, Helpdesk.Shared.Contracts.UserPasswordResetRequest req) =>
{
    var user = await userManager.FindByIdAsync(id.ToString());
    if (user is null) return Results.NotFound();

    var provided = !string.IsNullOrWhiteSpace(req.NewPassword);
    var newPassword = provided ? req.NewPassword! : $"Tmp!{Guid.NewGuid():N}";

    var token = await userManager.GeneratePasswordResetTokenAsync(user);
    var reset = await userManager.ResetPasswordAsync(user, token, newPassword);
    if (!reset.Succeeded)
        return Results.BadRequest(new ProblemDetails { Title = "Failed to reset password", Detail = string.Join("; ", reset.Errors.Select(e => e.Description)) });

    audit.Log("user.password.reset", new { UserId = user.Id, Generated = !provided });
    return Results.Ok(new Helpdesk.Shared.Contracts.UserPasswordResetResponse(newPassword, !provided));
});

// Admin: Users – enable/disable
api.MapGet("/users/disabled", async (ApplicationDbContext db) =>
{
    var now = DateTimeOffset.UtcNow;
    // Perform comparison client-side to avoid provider translation issues.
    var all = await db.Users.AsNoTracking()
        .Select(u => new { u.Id, u.LockoutEnd })
        .ToListAsync();
    var disabled = all
        .Where(u => u.LockoutEnd != null && u.LockoutEnd > now)
        .Select(u => u.Id)
        .ToList();
    return Results.Ok(disabled);
});

api.MapPost("/users/{id:guid}/disable", async (Guid id, UserManager<ApplicationUser> userManager, IAuditLogger audit) =>
{
    var user = await userManager.FindByIdAsync(id.ToString());
    if (user is null) return Results.NotFound();
    // Mark as disabled via lockout
    user.LockoutEnabled = true;
    user.LockoutEnd = DateTimeOffset.UtcNow.AddYears(100);
    var res = await userManager.UpdateAsync(user);
    if (!res.Succeeded)
        return Results.BadRequest(new ProblemDetails { Title = "Failed to disable user", Detail = string.Join("; ", res.Errors.Select(e => e.Description)) });
    audit.Log("user.disable", new { UserId = user.Id });
    var roles = (await userManager.GetRolesAsync(user)).ToArray();
    return Results.Ok(new Helpdesk.Shared.Contracts.UserSummary(user.Id, user.Email, user.UserName, roles, DateTime.UtcNow));
});

api.MapPost("/users/{id:guid}/enable", async (Guid id, UserManager<ApplicationUser> userManager, IAuditLogger audit) =>
{
    var user = await userManager.FindByIdAsync(id.ToString());
    if (user is null) return Results.NotFound();
    user.LockoutEnd = null;
    // Keep LockoutEnabled true so policy-driven lockout still functions
    var res = await userManager.UpdateAsync(user);
    if (!res.Succeeded)
        return Results.BadRequest(new ProblemDetails { Title = "Failed to enable user", Detail = string.Join("; ", res.Errors.Select(e => e.Description)) });
    audit.Log("user.enable", new { UserId = user.Id });
    var roles = (await userManager.GetRolesAsync(user)).ToArray();
    return Results.Ok(new Helpdesk.Shared.Contracts.UserSummary(user.Id, user.Email, user.UserName, roles, DateTime.UtcNow));
});

// Admin: Users – delete
api.MapDelete("/users/{id:guid}", async (Guid id, ApplicationDbContext db, UserManager<ApplicationUser> userManager, IAuditLogger audit) =>
{
    var user = await userManager.FindByIdAsync(id.ToString());
    if (user is null) return Results.NotFound();

    // Guard: prevent deleting if referenced by tickets/messages to avoid FK violations
    var referenced = await db.Tickets.AnyAsync(t => t.CreatedByUserId == id || t.AssignedToUserId == id)
                     || await db.TicketMessages.AnyAsync(m => m.AuthorUserId == id);
    if (referenced)
    {
        return Results.Conflict(new ProblemDetails { Title = "User is in use", Detail = "User is referenced by tickets or messages and cannot be deleted." });
    }

    var res = await userManager.DeleteAsync(user);
    if (!res.Succeeded)
        return Results.BadRequest(new ProblemDetails { Title = "Failed to delete user", Detail = string.Join("; ", res.Errors.Select(e => e.Description)) });
    audit.Log("user.delete", new { UserId = id });
    return Results.NoContent();
});

// Admin: AI Agents CRUD and avatar upload
api.MapGet("/ai/agents", async (ApplicationDbContext db) =>
{
    try
    {
        var profiles = await db.AiAgentProfiles.AsNoTracking().ToListAsync();
        var userIds = profiles.Select(p => p.UserId).Distinct().ToArray();
        var users = await db.Users.AsNoTracking()
            .Where(u => userIds.Contains(u.Id))
            .Select(u => new { u.Id, Email = u.Email ?? u.UserName ?? string.Empty })
            .ToListAsync();
        var emailMap = users.ToDictionary(u => u.Id, u => u.Email);

        var list = profiles
            .OrderBy(p => p.Name)
            .Select(p => new AiAgentSummary(p.Id, p.UserId, emailMap.TryGetValue(p.UserId, out var e) ? e : string.Empty, p.Name, p.Description, p.IsEnabled, p.AvatarImageUrl, p.Provider, p.Model, p.CreatedAt, p.UpdatedAt))
            .ToList();
        return Results.Ok(list);
    }
    catch (Exception ex)
    {
        return Results.Problem(title: "ai.list.error", detail: ex.ToString());
    }
});

api.MapGet("/ai/agents/{id:guid}", async (ApplicationDbContext db, Guid id) =>
{
    try
    {
        var profile = await db.AiAgentProfiles.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id);
        if (profile is null) return Results.NotFound();

        var email = await db.Users.AsNoTracking()
            .Where(u => u.Id == profile.UserId)
            .Select(u => u.Email ?? u.UserName ?? string.Empty)
            .FirstOrDefaultAsync() ?? string.Empty;

        var detail = new Helpdesk.Shared.Contracts.AiAgentDetail(
            profile.Id,
            profile.UserId,
            email,
            profile.Name,
            profile.Description,
            profile.IsEnabled,
            profile.AvatarImageUrl,
            profile.Provider,
            profile.Model,
            profile.SystemPrompt,
            profile.CreatedAt,
            profile.UpdatedAt);
        return Results.Ok(detail);
    }
    catch (Exception ex)
    {
        return Results.Problem(title: "ai.detail.error", detail: ex.ToString());
    }
});

api.MapPost("/ai/agents", async (
    ApplicationDbContext db,
    UserManager<ApplicationUser> userManager,
    RoleManager<ApplicationRole> roleManager,
    IAiAgentProfileDao dao,
    IAuditLogger audit,
    AiAgentCreateRequest req) =>
{
    if (string.IsNullOrWhiteSpace(req.Email) || string.IsNullOrWhiteSpace(req.Name))
        return Results.ValidationProblem(new Dictionary<string, string[]> { [nameof(req.Email)] = ["Email and Name are required."] });

    var email = req.Email.Trim();
    var existing = await userManager.FindByEmailAsync(email);
    if (existing is not null)
        return Results.Conflict(new ProblemDetails { Title = "AI agent already exists", Detail = $"A user with email '{email}' already exists." });

    var user = new ApplicationUser { Email = email, UserName = email, EmailConfirmed = true, CustomerAccountId = req.CustomerAccountId };
    // Create without password; AI users do not log in interactively
    var create = await userManager.CreateAsync(user);
    if (!create.Succeeded)
    {
        return Results.BadRequest(new ProblemDetails { Title = "Failed to create AI user", Detail = string.Join("; ", create.Errors.Select(e => e.Description)) });
    }
    if (!await roleManager.RoleExistsAsync(AppRoles.AI))
        await roleManager.CreateAsync(new ApplicationRole { Name = AppRoles.AI });
    await userManager.AddToRoleAsync(user, AppRoles.AI);

    var profile = await dao.CreateAsync(user.Id, req.Name.Trim(), req.Description?.Trim(), req.SystemPrompt, null, false, req.CustomerAccountId, req.Provider, req.Model, null);
    audit.Log("ai.create", new { profile.Id, profile.UserId, profile.Name });

    var summary = new AiAgentSummary(profile.Id, profile.UserId, email, profile.Name, profile.Description, profile.IsEnabled, profile.AvatarImageUrl, profile.Provider, profile.Model, profile.CreatedAt, profile.UpdatedAt);
    return Results.Created($"/api/ai/agents/{profile.Id}", summary);
});

api.MapPut("/ai/agents/{id:guid}", async (
    ApplicationDbContext db,
    IAiAgentProfileDao dao,
    IAuditLogger audit,
    Guid id,
    AiAgentUpdateRequest req) =>
{
    var profile = await db.AiAgentProfiles.FirstOrDefaultAsync(p => p.Id == id);
    if (profile is null) return Results.NotFound();

    profile.Name = req.Name?.Trim() ?? profile.Name;
    profile.Description = string.IsNullOrWhiteSpace(req.Description) ? null : req.Description!.Trim();
    profile.SystemPrompt = string.IsNullOrWhiteSpace(req.SystemPrompt) ? null : req.SystemPrompt!.Trim();
    profile.Provider = string.IsNullOrWhiteSpace(req.Provider) ? null : req.Provider!.Trim();
    profile.Model = string.IsNullOrWhiteSpace(req.Model) ? null : req.Model!.Trim();
    profile.IsEnabled = req.IsEnabled;
    await dao.UpdateAsync(profile);
    audit.Log("ai.update", new { profile.Id, profile.Name, profile.IsEnabled });
    return Results.Ok(new AiAgentSummary(profile.Id, profile.UserId,
        (await db.Users.AsNoTracking().Where(u => u.Id == profile.UserId).Select(u => u.Email ?? u.UserName ?? string.Empty).FirstAsync()),
        profile.Name, profile.Description, profile.IsEnabled, profile.AvatarImageUrl, profile.Provider, profile.Model, profile.CreatedAt, profile.UpdatedAt));
});

api.MapDelete("/ai/agents/{id:guid}", async (
    ApplicationDbContext db,
    UserManager<ApplicationUser> userManager,
    IAuditLogger audit,
    Guid id) =>
{
    var profile = await db.AiAgentProfiles.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id);
    if (profile is null) return Results.NotFound();

    var user = await userManager.FindByIdAsync(profile.UserId.ToString());
    if (user is not null)
    {
        var res = await userManager.DeleteAsync(user);
        if (!res.Succeeded)
            return Results.BadRequest(new ProblemDetails { Title = "Failed to delete AI user", Detail = string.Join("; ", res.Errors.Select(e => e.Description)) });
    }
    audit.Log("ai.delete", new { profile.Id, profile.UserId });
    return Results.NoContent();
});

api.MapPost("/ai/agents/{id:guid}/avatar", async (
    HttpRequest request,
    ApplicationDbContext db,
    IAvatarStorage storage,
    Microsoft.Extensions.Options.IOptions<AvatarUploadOptions> uploadOptions,
    IAiAgentProfileDao dao,
    IAuditLogger audit,
    Guid id) =>
{
    if (!request.HasFormContentType)
        return Results.Problem(title: "Expected multipart/form-data", statusCode: StatusCodes.Status400BadRequest);

    var form = await request.ReadFormAsync();
    var file = form.Files.GetFile("file");
    if (file is null || file.Length == 0) return Results.ValidationProblem(new Dictionary<string, string[]> { ["file"] = ["File is required."] });

    var profile = await db.AiAgentProfiles.FirstOrDefaultAsync(p => p.Id == id);
    if (profile is null) return Results.NotFound();

    var opts = uploadOptions.Value;
    var maxAllowed = opts.MaxFileSizeBytes <= 0 ? 2 * 1024 * 1024 : opts.MaxFileSizeBytes;
    if (file.Length > maxAllowed)
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["file"] = [$"File exceeds {maxAllowed} bytes limit."] });

    var contentType = string.IsNullOrWhiteSpace(file.ContentType) ? "application/octet-stream" : file.ContentType;
    if (opts.AllowedContentTypes is { Length: > 0 } && !opts.AllowedContentTypes.Contains(contentType, StringComparer.OrdinalIgnoreCase))
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["file"] = ["Content type not allowed."] });

    var ext = Path.GetExtension(file.FileName) ?? string.Empty;
    if (opts.AllowedExtensions is { Length: > 0 } && !opts.AllowedExtensions.Contains(ext, StringComparer.OrdinalIgnoreCase))
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["file"] = ["File extension not allowed."] });

    await using var stream = file.OpenReadStream();
    var blobUri = await storage.UploadAsync(profile.UserId, file.FileName, file.ContentType, stream, request.HttpContext.RequestAborted);

    profile.AvatarImageUrl = blobUri;
    await dao.UpdateAsync(profile);
    audit.Log("ai.avatar.upload", new { profile.Id, profile.UserId });
    return Results.Ok(new AiAgentAvatarUploadResponse(blobUri));
});

api.MapDelete("/settings/{key}", async (ApplicationDbContext db, IAuditLogger audit, string key) =>
{
    if (string.IsNullOrWhiteSpace(key)) return Results.BadRequest();
    var entity = await db.AppSettings.FirstOrDefaultAsync(s => s.Key == key);
    if (entity is null) return Results.NotFound();
    db.AppSettings.Remove(entity);
    await db.SaveChangesAsync();
    audit.Log("settings.delete", new { Key = key });
    return Results.NoContent();
});

app.Run();

// For WebApplicationFactory integration tests
public partial class Program { }
