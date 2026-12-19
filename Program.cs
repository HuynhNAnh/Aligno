using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Aligno.Application.Common;
using Aligno.Application.Interfaces;
using Aligno.Application.Validators;
using Aligno.Infrastructure.BackgroundJobs;
using Aligno.Infrastructure.Email;
using Aligno.Infrastructure.Export;
using Aligno.Infrastructure.Ml;
using Aligno.Infrastructure.Persistence;
using Aligno.Infrastructure.Realtime;
using Aligno.Infrastructure.Security;
using Aligno.Infrastructure.Services;
using Aligno.Infrastructure.Storage;
using Aligno.Middlewares;
using FluentValidation;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using Npgsql;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

// Render / Cloud PaaS dynamic PORT binding (binds 0.0.0.0:$PORT when PORT env var is provided)
var cloudPort = Environment.GetEnvironmentVariable("PORT");
if (!string.IsNullOrWhiteSpace(cloudPort))
{
    builder.WebHost.UseUrls($"http://0.0.0.0:{cloudPort}");
}

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
});

// 1. Database (PostgreSQL / Supabase via EF Core 10 + Npgsql)
var rawConnectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? Environment.GetEnvironmentVariable("DATABASE_URL")
    ?? throw new InvalidOperationException("Chưa cấu hình ConnectionStrings:DefaultConnection (hoặc DATABASE_URL).");

builder.Services.AddDbContext<AlignoDbContext>(options =>
    options.UseNpgsql(BuildPostgresConnectionString(rawConnectionString)));

// 2. Core & Caching
builder.Services.AddMemoryCache();
builder.Services.AddHttpContextAccessor();

// 3. Controllers + FluentValidation + Enum JSON Serialization
builder.Services.AddValidatorsFromAssemblyContaining<RegisterRequestValidator>();
builder.Services.AddScoped<ValidationActionFilter>();

builder.Services.AddControllers(options =>
{
    options.Filters.AddService<ValidationActionFilter>();
}).AddJsonOptions(options =>
{
    options.JsonSerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
    options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: true));
});

// 4. SignalR Realtime Hubs
builder.Services.AddSignalR()
    .AddJsonProtocol(options =>
    {
        options.PayloadSerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
        options.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: true));
    });

// 5. CORS (Supports separate SPA dev server with WebSocket Credentials + Same-Origin wwwroot)
var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()
                     ?? ["http://localhost:3000", "http://localhost:5173", "http://localhost:4200"];

builder.Services.AddCors(options =>
{
    options.AddPolicy("AlignoCors", policy =>
    {
        policy.WithOrigins(allowedOrigins)
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials();
    });
});

// 6. JWT Bearer Authentication (HTTP Header + SignalR ?access_token= query string)
var jwtSection = builder.Configuration.GetSection("Jwt");
var signingKey = jwtSection["SigningKey"] ?? throw new InvalidOperationException("Jwt:SigningKey is required.");

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwtSection["Issuer"] ?? "Aligno.Api",
            ValidAudience = jwtSection["Audience"] ?? "Aligno.Client",
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey)),
            ClockSkew = TimeSpan.FromSeconds(30)
        };

        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                var accessToken = context.Request.Query["access_token"];
                var path = context.HttpContext.Request.Path;
                if (!string.IsNullOrEmpty(accessToken) && path.StartsWithSegments("/hubs"))
                {
                    context.Token = accessToken;
                }
                return Task.CompletedTask;
            }
        };
    });

builder.Services.AddAuthorization();

// 7. Infrastructure & Domain Services DI
builder.Services.AddSingleton<PresenceTracker>();
builder.Services.AddScoped<ICurrentUserService, CurrentUserService>();
builder.Services.AddScoped<IJwtTokenService, JwtTokenService>();
builder.Services.AddScoped<IPermissionService, PermissionService>();
builder.Services.AddScoped<IRealtimeNotifier, SignalRNotifier>();
builder.Services.AddScoped<IFileStorageService, LocalFileStorageService>();
builder.Services.AddScoped<IEmailService, EmailService>();
builder.Services.AddScoped<IReportExportService, ReportExportService>();
builder.Services.AddScoped<INotificationDispatcher, NotificationDispatcher>();

builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<UserService>();
builder.Services.AddScoped<WorkspaceService>();
builder.Services.AddScoped<InvitationService>();
builder.Services.AddScoped<ProjectService>();
builder.Services.AddScoped<SprintService>();
builder.Services.AddScoped<TaskService>();
builder.Services.AddScoped<TimeTrackingService>();
builder.Services.AddScoped<CollaborationService>();
builder.Services.AddScoped<NotificationService>();
builder.Services.AddScoped<ReportService>();
builder.Services.AddScoped<AdminService>();

// Machine Learning (ML.NET in-process engine)
builder.Services.AddSingleton<MlModelRegistry>();
builder.Services.AddScoped<MlFeatureExtractor>();
builder.Services.AddScoped<MlPredictionService>();

// 8. Background Workers
builder.Services.AddHostedService<DeadlineReminderWorker>();
builder.Services.AddHostedService<SprintDailySnapshotWorker>();
builder.Services.AddHostedService<AbandonedTimerGuardWorker>();
builder.Services.AddHostedService<TokenCleanupWorker>();
builder.Services.AddHostedService<MlModelTrainingWorker>();

// 9. Swagger / OpenAPI
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "Aligno Backend API",
        Version = "v1",
        Description = """
            **ASP.NET Core 10 Backend API cho nền tảng quản lý dự án & công việc nhóm Aligno**
            - **Mô hình**: Multi-Workspace · Scrumban (Backlog + Sprint + Kanban) · Mandatory PM Review Gate (`BR-04`) · Time Tracking (`BR-07`) · Realtime SignalR (`/hubs/project-board`, `/hubs/notifications`)
            - **Cách xác thực**: Đăng ký (`POST /api/v1/auth/register`) → Xác thực (`POST /api/v1/auth/verify-email`) → Đăng nhập (`POST /api/v1/auth/login`) → dán `data.accessToken` vào mục **Authentication (Bearer)**.
            """
    });

    var xmlFile = $"{System.Reflection.Assembly.GetExecutingAssembly().GetName().Name}.xml";
    var xmlPath = Path.Combine(AppContext.BaseDirectory, xmlFile);
    if (File.Exists(xmlPath))
    {
        options.IncludeXmlComments(xmlPath, includeControllerXmlComments: true);
    }

    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Nhập JWT Access Token (không cần gõ chữ 'Bearer ')."
    });

    options.AddSecurityRequirement(document => new OpenApiSecurityRequirement
    {
        [new OpenApiSecuritySchemeReference("Bearer", document)] = []
    });
});

var app = builder.Build();

// Auto-Migrate & Seed Demo Data on Startup
if (app.Configuration.GetValue("Database:AutoMigrate", true))
{
    if (rawConnectionString.Contains("YOUR_SUPABASE_DB_PASSWORD", StringComparison.OrdinalIgnoreCase))
    {
        throw new InvalidOperationException(
            "Chưa cấu hình mật khẩu Supabase! Hãy chạy lệnh:\n" +
            "dotnet user-secrets set \"ConnectionStrings:DefaultConnection\" \"<chuỗi Session Pooler từ nút Connect trên Supabase>\"");
    }

    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<AlignoDbContext>();
    var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();
    await db.Database.MigrateAsync();

    if (app.Configuration.GetValue("Database:SeedDemoData", false))
    {
        await DbSeeder.SeedAsync(db, logger);
    }

    await AdminBootstrapSeeder.EnsureSystemAdminAsync(db, app.Configuration, logger);
}

// Middleware Pipeline
app.UseForwardedHeaders();
app.UseMiddleware<GlobalExceptionMiddleware>();

if (app.Environment.IsDevelopment() || app.Configuration.GetValue("Features:EnableApiDocs", true))
{
    app.UseSwagger();
    app.UseSwaggerUI(c =>
    {
        c.SwaggerEndpoint("/swagger/v1/swagger.json", "Aligno API v1");
        c.RoutePrefix = "swagger";
    });
    app.MapScalarApiReference(options =>
    {
        options
            .WithTitle("Aligno API Explorer")
            .WithTheme(ScalarTheme.Purple)
            .WithOpenApiRoutePattern("/swagger/{documentName}/swagger.json")
            .AddPreferredSecuritySchemes(["Bearer"]);
    });
    app.MapGet("/api-docs", () => Results.Redirect("/scalar/v1"));
}

// Serve Frontend static files from wwwroot/ with explicit UTF-8 charset for .html and .js
var wwwrootPath = Path.Combine(app.Environment.ContentRootPath, "wwwroot");
var wwwrootIndex = Path.Combine(wwwrootPath, "index.html");
if (Directory.Exists(wwwrootPath))
{
    app.UseDefaultFiles();
    app.UseStaticFiles(new StaticFileOptions
    {
        OnPrepareResponse = context =>
        {
            var extension = Path.GetExtension(context.File.Name);
            if ((extension.Equals(".html", StringComparison.OrdinalIgnoreCase) ||
                 extension.Equals(".js", StringComparison.OrdinalIgnoreCase)) &&
                context.Context.Response.ContentType is { } ct &&
                !ct.Contains("charset=", StringComparison.OrdinalIgnoreCase))
            {
                context.Context.Response.ContentType += "; charset=utf-8";
            }
            if (app.Environment.IsDevelopment())
            {
                context.Context.Response.Headers.CacheControl = "no-cache, no-store, must-revalidate";
            }
        }
    });
}

app.UseRouting();
app.UseCors("AlignoCors");
app.UseAuthentication();
app.UseMiddleware<ActiveUserCheckMiddleware>();
app.UseAuthorization();

app.MapControllers();
app.MapHub<ProjectBoardHub>("/hubs/project-board");
app.MapHub<NotificationHub>("/hubs/notifications");

// Health / Info endpoint
app.MapGet("/api/v1/health", () => Results.Ok(ApiResponse<object>.Ok(new
{
    service = "Aligno Backend API",
    version = "1.0.0",
    framework = ".NET 10",
    utcTime = DateTime.UtcNow
})));

// Ensure unmatched /api/* routes return JSON 404 ProblemDetails (never swallowed by SPA fallback)
app.Map("/api/{**catchAll}", async context =>
{
    context.Response.StatusCode = StatusCodes.Status404NotFound;
    context.Response.ContentType = "application/problem+json; charset=utf-8";
    await context.Response.WriteAsJsonAsync(new
    {
        type = "https://aligno.app/errors/err-not-found",
        title = "Endpoint not found",
        status = 404,
        errorCode = ErrorCodes.NotFound,
        detail = $"Không tìm thấy endpoint '{context.Request.Path}'.",
        traceId = context.TraceIdentifier
    });
});

// Redirect /app (no trailing slash) cleanly to /app/
app.MapGet("/app", () => Results.Redirect("/app/"));

// Conditional SPA Fallback only when wwwroot/index.html is actually present
if (File.Exists(wwwrootIndex))
{
    app.MapFallback(async context =>
    {
        if (context.Request.Path.StartsWithSegments("/api") ||
            context.Request.Path.StartsWithSegments("/hubs") ||
            context.Request.Path.StartsWithSegments("/swagger") ||
            context.Request.Path.StartsWithSegments("/scalar"))
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }
        context.Response.ContentType = "text/html; charset=utf-8";
        await context.Response.SendFileAsync(wwwrootIndex);
    });
}

app.Run();

static string BuildPostgresConnectionString(string raw)
{
    var trimmed = raw.Trim();
    NpgsqlConnectionStringBuilder csb;

    if (trimmed.StartsWith("postgres://", StringComparison.OrdinalIgnoreCase) ||
        trimmed.StartsWith("postgresql://", StringComparison.OrdinalIgnoreCase))
    {
        // Parse from the LAST '@' so unencoded '@', '#', '!' characters in DB passwords still work cleanly
        var schemeEnd = trimmed.IndexOf("://", StringComparison.Ordinal) + 3;
        var rest = trimmed[schemeEnd..];
        var atIdx = rest.LastIndexOf('@');
        if (atIdx < 0)
            throw new InvalidOperationException("Chuỗi kết nối PostgreSQL URI không hợp lệ (thiếu '@').");

        var userPart = rest[..atIdx];
        var hostAndPath = rest[(atIdx + 1)..];
        var colonUserIdx = userPart.IndexOf(':');
        var username = colonUserIdx >= 0 ? userPart[..colonUserIdx] : userPart;
        var password = colonUserIdx >= 0 ? userPart[(colonUserIdx + 1)..] : string.Empty;

        var slashIdx = hostAndPath.IndexOf('/');
        var hostPort = slashIdx >= 0 ? hostAndPath[..slashIdx] : hostAndPath;
        var dbAndQuery = slashIdx >= 0 ? hostAndPath[(slashIdx + 1)..] : "postgres";
        var qIdx = dbAndQuery.IndexOf('?');
        var database = qIdx >= 0 ? dbAndQuery[..qIdx] : dbAndQuery;

        var portColonIdx = hostPort.LastIndexOf(':');
        var host = portColonIdx >= 0 ? hostPort[..portColonIdx] : hostPort;
        var port = portColonIdx >= 0 && int.TryParse(hostPort[(portColonIdx + 1)..], out var parsedPort) ? parsedPort : 5432;

        csb = new NpgsqlConnectionStringBuilder
        {
            Host = host,
            Port = port,
            Database = string.IsNullOrWhiteSpace(database) ? "postgres" : database,
            Username = Uri.UnescapeDataString(username),
            Password = Uri.UnescapeDataString(password),
            SslMode = SslMode.Require,
            Pooling = true
        };
    }
    else
    {
        csb = new NpgsqlConnectionStringBuilder(trimmed);
    }

    // Supabase Nano Session Pooler resilience: keep enough slots for concurrent UI loads,
    // prune idle sockets quickly, keep TCP alive, and fail fast on stalled reads.
    if (!csb.ContainsKey("Maximum Pool Size") && !csb.ContainsKey("MaxPoolSize"))
        csb.MaxPoolSize = 15;
    if (!csb.ContainsKey("Connection Idle Lifetime"))
        csb.ConnectionIdleLifetime = 20;
    if (!csb.ContainsKey("Connection Pruning Interval"))
        csb.ConnectionPruningInterval = 10;
    if (!csb.ContainsKey("Keepalive"))
        csb.KeepAlive = 20;
    if (!csb.ContainsKey("Timeout"))
        csb.Timeout = 15;
    if (!csb.ContainsKey("Command Timeout"))
        csb.CommandTimeout = 15;

    // Supabase Transaction Pooler (port 6543) requires disabling prepared statements / reset-on-close
    if (csb.Port == 6543)
    {
        csb.MaxAutoPrepare = 0;
        csb.NoResetOnClose = true;
    }

    return csb.ConnectionString;
}
