using Caching.NET.Extensions;
using GSS.Api.Extensions.Core;
using GSS.Api.Extensions.Features;
using GSS.Api.Extensions.Middleware;
using GSS.Api.Helpers;
using OpenTelemetry.NET.Extensions;
using Serilog;

namespace GSS.Api;

/// <summary>
/// Entry point. An explicit class so WebApplicationFactory can reference it.
/// </summary>
public class Program
{
    public static async Task Main(string[] args)
    {
        // Bootstrap logger so startup failures are logged before the real logger exists.
        Log.Logger = new LoggerConfiguration()
            .WriteTo.Console()
            .CreateBootstrapLogger();

        try
        {
            Log.Information("Starting GSS API");

            // Local secrets (git-ignored .env); real environment variables win.
            string? envFile = LocalEnvFile.LoadForApi();
            if (envFile is not null)
            {
                Log.Information("Loaded local settings from {EnvFile}", envFile);
            }

            // appsettings.json plus env var / command-line overrides; no per-environment files.
            var builder = WebApplication.CreateBuilder(args);

            try
            {
                // Share link tokens and launch keys travel in the URL path: redact them in every log event.
                builder.AddObservability(
                    configureAppSettings: null,
                    configureOptions: null,
                    configureSerilog: logger => logger.Enrich.With<ShareLinkTokenLogEnricher>());
            }
            catch (InvalidOperationException ex) when (ex.Message.Contains("AddObservability may only be called once per process lifetime"))
            {
                // Multiple WebApplicationFactory instances in test scenarios call this once each; skip the error.
            }

            builder.Services.ConfigureApiServices(builder.Configuration);

            var app = builder.Build();

            // ApiPipeline.NET's guards read IHostEnvironment; align it with AppSettings:Environment first.
            app.UseConfiguredEnvironment();

            app.ConfigureMiddleware();

            app.ConfigureHealthCheckEndpoints();

            app.ConfigureOpenApiEndpoints();

            // Fail fast on a misconfigured cache.
            app.Services.ValidateCachingRegistration();

            await app.StartAsync();

            Log.Information("GSS API started successfully");

            await app.WaitForShutdownAsync();
        }
        catch (Exception ex)
        {
            Log.Fatal(ex, "GSS API terminated unexpectedly");
            throw;
        }
        finally
        {
            Log.CloseAndFlush();
        }
    }
}
