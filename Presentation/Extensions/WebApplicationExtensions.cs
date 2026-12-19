using Aligno.Application.Common;
using Aligno.Infrastructure.Persistence;
using Aligno.Infrastructure.Realtime;
using Aligno.Presentation.Middlewares;
using Microsoft.EntityFrameworkCore;
using Scalar.AspNetCore;

namespace Aligno.Presentation.Extensions;

public static class WebApplicationExtensions
{
    public static async Task InitializeAlignoDatabaseAsync(this WebApplication app)
    {
        if (!app.Configuration.GetValue("Database:AutoMigrate", true))
            return;

        var rawConnectionString = ServiceCollectionExtensions.ResolveConnectionString(app.Configuration);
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

    public static WebApplication UseAlignoPipeline(this WebApplication app)
    {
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

        app.MapGet("/api/v1/health", () => Results.Ok(ApiResponse<object>.Ok(new
        {
            service = "Aligno Backend API",
            version = "1.0.0",
            framework = ".NET 10",
            utcTime = DateTime.UtcNow
        })));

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

        app.MapGet("/app", () => Results.Redirect("/app/"));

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

        return app;
    }
}
