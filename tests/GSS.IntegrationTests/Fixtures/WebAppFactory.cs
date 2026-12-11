using System.Net.Http.Headers;
using GSS.Api;
using GSS.Business.Services.Interfaces;
using GSS.Infrastructure.Helpers;
using GSS.Infrastructure.Interfaces;
using GSS.Util.Models;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace GSS.IntegrationTests.Fixtures;

/// <summary>
/// Runs the API against the test database from <see cref="TestDatabaseSettings"/> (never the developer database).
/// Creates the database if missing; the app's startup migrations create the schema.
/// </summary>
public class WebAppFactory : WebApplicationFactory<Program>
{
    /// <summary>The CAPTCHA site key the test host serves with public links.</summary>
    public const string CaptchaSiteKey = "test-captcha-site-key";

    private static bool s_databaseEnsured;

    static WebAppFactory()
    {
        // Set environment variable so AddObservability() in Program.Main reads a valid CollectorUrl
        // The double underscore is converted to colon by ASP.NET Configuration
        Environment.SetEnvironmentVariable("OpenTelemetryOptions__CollectorUrl", "http://localhost:4317");
    }

    /// <summary>Creates the test database if missing. Call before CreateClient.</summary>
    public static void EnsureTestDatabaseExists()
    {
        if (s_databaseEnsured)
        {
            return;
        }

        TestDatabaseSettings.EnsureDatabase();
        s_databaseEnsured = true;
    }

    /// <summary>Truncates every dbo table except the journal; call at the start of each test. Retries on deadlock (1205).</summary>
    public async Task ResetDatabaseAsync(CancellationToken cancellationToken = default)
    {
        // Start the host first so its migrations create the schema.
        _ = Server;
        await TestDatabaseReset.ResetAsync(TestDatabaseSettings.ConnectionString(), cancellationToken).ConfigureAwait(false);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        Dictionary<string, string?> overrides = new Dictionary<string, string?>
        {
            ["AppSettings:ApplicationName"] = "gss-api-dev",
            ["AppSettings:Environment"] = "Testing",
            ["CacheOptions:Enabled"] = "false",
            ["OpenTelemetryOptions:CollectorUrl"] = "http://localhost:4317",
            ["OpenTelemetryOptions:EnableTracing"] = "false",
            ["OpenTelemetryOptions:EnableMetrics"] = "false",
            ["OpenTelemetryOptions:EnableLogging"] = "false",
            ["ApiPipeline:RateLimiting:Enabled"] = "false",
            // Testing is not Development, so ApiPipeline.NET refuses a loopback-only proxy trust set.
            ["ApiPipeline:ForwardedHeaders:KnownNetworks:0"] = "10.0.0.0/8",
            ["ApiPipeline:ForwardedHeaders:ClearDefaultProxies"] = "true",
            // External service URLs (mocked by FakeSsoV2Service; still validated at startup)
            ["SsoV2Service:Url"] = FakeSsoV2Service.Issuer,
            ["SsoV2Service:Issuer"] = FakeSsoV2Service.Issuer,
            ["SsoV2Service:ClientId"] = "gss-test",
            ["SsoV2Service:ClientSecret"] = "test-only-secret",
            ["SsoV2Service:RedirectUri"] = "http://localhost:4200/auth/callback",
            ["ShareLinks:TokenKeys:1"] = "AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8=",
            // Startup requires both keys; tests that open public links replace the verifier (no provider is called).
            ["Captcha:SiteKey"] = CaptchaSiteKey,
            ["Captcha:SecretKey"] = "test-only-captcha-secret",
            ["MisService:Url"] = "https://mis.internal.example.com",
            ["AsmService:Url"] = "https://asm.internal.example.com",
        };

        // Override Read and Write: appsettings.json points at the dev database.
        foreach (var setting in TestDatabaseSettings.ToConfigurationOverrides())
        {
            overrides[setting.Key] = setting.Value;
        }

        builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(overrides));

        // Fake SSO only; the real auth handler still runs.
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<ISsoV2Service>();
            services.AddSingleton<ISsoV2Service, FakeSsoV2Service>();

            // Test-only endpoints (ProtectedProbeController, PagedProbeController, IdempotencyProbeController) for authentication, OpenAPI and idempotency tests.
            services.AddControllers().AddApplicationPart(typeof(ProtectedProbeController).Assembly);

            // Pass-through wrapper so a test can simulate a database outage after startup.
            services.RemoveAll<IDapperConnectionFactory>();
            services.RemoveAll<IHealthCheckConnectionFactory>();
            services.AddSingleton(serviceProvider => new SwitchableConnectionFactory(
                ActivatorUtilities.CreateInstance<DapperConnectionFactory>(serviceProvider),
                ActivatorUtilities.CreateInstance<HealthCheckConnectionFactory>(serviceProvider)));
            services.AddSingleton<IDapperConnectionFactory>(serviceProvider =>
                serviceProvider.GetRequiredService<SwitchableConnectionFactory>());
            services.AddSingleton<IHealthCheckConnectionFactory>(serviceProvider =>
                serviceProvider.GetRequiredService<SwitchableConnectionFactory>());
        });
    }

    /// <summary>The app's connection factory; set <see cref="SwitchableConnectionFactory.FailReads"/> to simulate a read outage.</summary>
    public SwitchableConnectionFactory Connections => Services.GetRequiredService<SwitchableConnectionFactory>();

    /// <summary>Default client sends a valid test token; tests clear it for anonymous calls.</summary>
    protected override void ConfigureClient(HttpClient client)
    {
        base.ConfigureClient(client);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", FakeSsoV2Service.ValidToken);
    }
}
