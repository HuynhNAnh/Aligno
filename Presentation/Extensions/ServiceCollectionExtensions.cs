using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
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
using Aligno.Presentation.Middlewares;
using FluentValidation;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using Npgsql;

namespace Aligno.Presentation.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddAlignoPlatform(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            options.KnownIPNetworks.Clear();
            options.KnownProxies.Clear();
        });

        // 1. Database (PostgreSQL / Supabase via EF Core 10 + Npgsql)
        var rawConnectionString = ResolveConnectionString(configuration);
        services.AddDbContext<AlignoDbContext>(options =>
            options.UseNpgsql(BuildPostgresConnectionString(rawConnectionString)));

        // 2. Core & Caching
        services.AddMemoryCache();
        services.AddHttpContextAccessor();

        // 3. Controllers + FluentValidation + Enum JSON Serialization
        services.AddValidatorsFromAssemblyContaining<RegisterRequestValidator>();
        services.AddScoped<ValidationActionFilter>();

        services.AddControllers(options =>
        {
            options.Filters.AddService<ValidationActionFilter>();
        }).AddJsonOptions(options =>
        {
            options.JsonSerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
            options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: true));
        });

        // 4. SignalR Realtime Hubs
        services.AddSignalR()
            .AddJsonProtocol(options =>
            {
                options.PayloadSerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
                options.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: true));
            });

        // 5. CORS
        var allowedOrigins = configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()
                             ?? ["http://localhost:3000", "http://localhost:5173", "http://localhost:4200"];

        services.AddCors(options =>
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
        var jwtSection = configuration.GetSection("Jwt");
        var signingKey = jwtSection["SigningKey"] ?? throw new InvalidOperationException("Jwt:SigningKey is required.");

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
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

        services.AddAuthorization();

        // 7. Infrastructure, Domain & ML.NET Services
        services.AddSingleton<PresenceTracker>();
        services.AddScoped<ICurrentUserService, CurrentUserService>();
        services.AddScoped<IJwtTokenService, JwtTokenService>();
        services.AddScoped<IPermissionService, PermissionService>();
        services.AddScoped<IRealtimeNotifier, SignalRNotifier>();
        services.AddScoped<IFileStorageService, LocalFileStorageService>();
        services.AddScoped<IEmailService, EmailService>();
        services.AddScoped<IReportExportService, ReportExportService>();
        services.AddScoped<INotificationDispatcher, NotificationDispatcher>();

        services.AddScoped<AuthService>();
        services.AddScoped<UserService>();
        services.AddScoped<WorkspaceService>();
        services.AddScoped<InvitationService>();
        services.AddScoped<ProjectService>();
        services.AddScoped<SprintService>();
        services.AddScoped<TaskService>();
        services.AddScoped<TimeTrackingService>();
        services.AddScoped<CollaborationService>();
        services.AddScoped<NotificationService>();
        services.AddScoped<ReportService>();
        services.AddScoped<AdminService>();

        services.AddSingleton<MlModelRegistry>();
        services.AddScoped<MlFeatureExtractor>();
        services.AddScoped<MlPredictionService>();
        services.AddScoped<MlAssistantService>();

        // 8. Background Workers
        services.AddHostedService<DeadlineReminderWorker>();
        services.AddHostedService<SprintDailySnapshotWorker>();
        services.AddHostedService<AbandonedTimerGuardWorker>();
        services.AddHostedService<TokenCleanupWorker>();
        services.AddHostedService<MlModelTrainingWorker>();

        // 9. Swagger / OpenAPI
        services.AddEndpointsApiExplorer();
        services.AddSwaggerGen(options =>
        {
            options.SwaggerDoc("v1", new OpenApiInfo
            {
                Title = "Aligno Backend API",
                Version = "v1",
                Description = """
                    **ASP.NET Core 10 Backend API cho nền tảng quản lý dự án & công việc nhóm Aligno**
                    - **Mô hình**: Multi-Workspace · Scrumban (Backlog + Sprint + Kanban) · Mandatory PM Review Gate (`BR-04`) · Time Tracking (`BR-07`) · Realtime SignalR (`/hubs/project-board`, `/hubs/notifications`) · ML.NET (`UC-48..UC-51`)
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

        return services;
    }

    public static string ResolveConnectionString(IConfiguration configuration) =>
        configuration.GetConnectionString("DefaultConnection")
        ?? Environment.GetEnvironmentVariable("DATABASE_URL")
        ?? throw new InvalidOperationException("Chưa cấu hình ConnectionStrings:DefaultConnection (hoặc DATABASE_URL).");

    private static string BuildPostgresConnectionString(string raw)
    {
        var trimmed = raw.Trim();
        NpgsqlConnectionStringBuilder csb;

        if (trimmed.StartsWith("postgres://", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("postgresql://", StringComparison.OrdinalIgnoreCase))
        {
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

        if (csb.Port == 6543)
        {
            csb.MaxAutoPrepare = 0;
            csb.NoResetOnClose = true;
        }

        return csb.ConnectionString;
    }
}
