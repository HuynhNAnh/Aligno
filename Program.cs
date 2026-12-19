using Aligno.Presentation.Extensions;

var builder = WebApplication.CreateBuilder(args);

// Render / Cloud PaaS dynamic PORT binding (binds 0.0.0.0:$PORT when PORT env var is provided)
var cloudPort = Environment.GetEnvironmentVariable("PORT");
if (!string.IsNullOrWhiteSpace(cloudPort))
{
    builder.WebHost.UseUrls($"http://0.0.0.0:{cloudPort}");
}

builder.Services.AddAlignoPlatform(builder.Configuration);

var app = builder.Build();

await app.InitializeAlignoDatabaseAsync();
app.UseAlignoPipeline();

app.Run();
