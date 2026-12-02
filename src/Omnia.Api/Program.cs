using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Omnia.Api.Auth;
using Omnia.Api.Data;
using Omnia.Api.Hubs;
using Omnia.Api.Infrastructure;
using Omnia.Api.Realtime;
using Omnia.Api.Services;
using Omnia.Api.Telemetry;
using Omnia.Shared.Realtime;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

var builder = WebApplication.CreateBuilder(args);

var jwtOptions = builder.Configuration.GetSection(JwtOptions.SectionName).Get<JwtOptions>() ?? new JwtOptions();
jwtOptions.Validate();

var connectionString = builder.Configuration.GetConnectionString("Default");
if (string.IsNullOrWhiteSpace(connectionString))
{
    throw new InvalidOperationException("Configuration 'ConnectionStrings:Default' is required.");
}

var databaseConnectionString = new NpgsqlConnectionStringBuilder(connectionString)
{
    MaxPoolSize = builder.Configuration.GetValue("Database:MaxPoolSize", 20)
}.ConnectionString;

builder.Logging.ClearProviders();
builder.Logging.AddJsonConsole(options =>
{
    options.IncludeScopes = true;
    options.UseUtcTimestamp = true;
});

builder.Services.AddControllers();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<DatabaseExceptionHandler>();
builder.Services.AddDbContext<OmniaDbContext>(options =>
    options.UseNpgsql(databaseConnectionString, npgsql =>
    {
        npgsql.EnableRetryOnFailure(
            maxRetryCount: 5,
            maxRetryDelay: TimeSpan.FromSeconds(10),
            errorCodesToAdd: null);
        npgsql.CommandTimeout(builder.Configuration.GetValue("Database:CommandTimeoutSeconds", 15));
    }));
builder.Services.AddOmniaAuth(jwtOptions);
builder.Services.AddOmniaRealtime(builder.Configuration);
builder.Services.AddScoped<IClipService, ClipService>();
builder.Services.AddHostedService<ClipRetentionService>();
builder.Services.AddHealthChecks()
    .AddCheck<DatabaseReadinessHealthCheck>("database", tags: ["ready"]);

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;

    // Behind a reverse proxy on another host/container, list its address here so X-Forwarded-For
    // is trusted and rate limiting sees the real client. Loopback is trusted by default.
    foreach (var proxy in builder.Configuration.GetSection("ForwardedHeaders:KnownProxies").Get<string[]>() ?? [])
    {
        if (System.Net.IPAddress.TryParse(proxy, out var address))
        {
            options.KnownProxies.Add(address);
        }
    }
});

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("auth", context => RateLimitPartition.GetFixedWindowLimiter(
        ClientKey(context),
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 20,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0
        }));
    options.AddPolicy("api", context => RateLimitPartition.GetFixedWindowLimiter(
        ClientKey(context),
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 300,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0
        }));
    options.OnRejected = async (context, cancellationToken) =>
    {
        OmniaTelemetry.RateLimitRejections.Add(1);
        context.HttpContext.Response.Headers.RetryAfter = "60";
        await context.HttpContext.Response.WriteAsJsonAsync(
            new ProblemDetails
            {
                Title = "Too many requests. Try again later.",
                Status = StatusCodes.Status429TooManyRequests
            },
            cancellationToken);
    };
});

var telemetry = builder.Services.AddOpenTelemetry()
    .ConfigureResource(resource => resource.AddService(OmniaTelemetry.ServiceName))
    .WithTracing(tracing => tracing
        .AddSource(OmniaTelemetry.ServiceName)
        .AddSource("Npgsql")
        .AddAspNetCoreInstrumentation()
        .AddHttpClientInstrumentation())
    .WithMetrics(metrics => metrics
        .AddMeter(OmniaTelemetry.ServiceName)
        .AddAspNetCoreInstrumentation()
        .AddHttpClientInstrumentation()
        .AddRuntimeInstrumentation());

var otlpEndpoint = builder.Configuration["OpenTelemetry:Endpoint"];
if (!string.IsNullOrWhiteSpace(otlpEndpoint))
{
    var endpoint = new Uri(otlpEndpoint);
    telemetry
        .WithTracing(tracing => tracing.AddOtlpExporter(exporter => exporter.Endpoint = endpoint))
        .WithMetrics(metrics => metrics.AddOtlpExporter(exporter => exporter.Endpoint = endpoint));
}

var app = builder.Build();

var migrateOnly = builder.Configuration.GetValue("Database:MigrateOnly", false);
var migrateOnStartup = builder.Configuration.GetValue("Database:MigrateOnStartup", true);
await DatabaseMigrator.ApplyAsync(app.Services, migrateOnStartup, app.Lifetime.ApplicationStopping);

// One-shot deploy job: apply the schema, exit non-zero on failure, never start serving.
if (migrateOnly)
{
    return;
}

app.UseExceptionHandler();
app.UseForwardedHeaders();
app.UseMiddleware<RequestLoggingMiddleware>();
app.UseStatusCodePages();
app.UseRateLimiter();
app.UseCors(RealtimeServiceCollectionExtensions.ClientCorsPolicy);
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.MapHub<ClipHub>(HubRoutes.Clips);
app.MapHealthChecks("/live", new HealthCheckOptions { Predicate = _ => false });
app.MapHealthChecks("/ready");
app.MapHealthChecks("/health");

app.Run();

static string ClientKey(HttpContext context) =>
    context.Connection.RemoteIpAddress?.ToString() ?? "unknown";

public partial class Program;
