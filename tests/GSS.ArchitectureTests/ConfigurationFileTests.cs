using System.Reflection;
using Caching.NET.Options;
using FluentAssertions;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace GSS.ArchitectureTests;

/// <summary>Configuration comes from appsettings.json only; there are no environment-specific files.</summary>
[Trait("Category", TestCategories.Unit)]
public class ConfigurationFileTests
{
    [Fact]
    public void Source_HasNoEnvironmentSpecificAppSettings()
    {
        string src = Path.Combine(RepositoryPaths.Root, "src");

        string[] extra = [.. Directory.EnumerateFiles(src, "appsettings.*.json", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Select(f => Path.GetRelativePath(src, f))];

        extra.Should().BeEmpty(
            because: "settings live in appsettings.json (overridden by environment variables); AppSettings:Environment is the only environment switch");
    }

    /// <summary>
    /// An [EnableRateLimiting] policy missing from config fails only when a request reaches the endpoint, so every name
    /// the Api uses must be defined in ApiPipeline:RateLimiting:Policies.
    /// </summary>
    [Fact]
    public void RateLimitPolicies_UsedByEndpoints_AreConfigured()
    {
        IConfiguration configuration = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(RepositoryPaths.Root, "src", "GSS.Api", "appsettings.json"))
            .Build();
        string?[] configured = [.. configuration.GetSection("ApiPipeline:RateLimiting:Policies").GetChildren().Select(p => p["Name"])];

        string[] used = [.. typeof(GSS.Api.Controllers.SsoController).Assembly.GetTypes()
            .SelectMany(t => t.GetMethods().Cast<MemberInfo>().Append(t))
            .SelectMany(m => m.GetCustomAttributes<EnableRateLimitingAttribute>())
            .Select(a => a.PolicyName!)
            .Distinct()];

        used.Should().NotBeEmpty().And.BeSubsetOf(configured);
    }

    /// <summary>
    /// The CAPTCHA provider call is on every public link opening, so a slow provider must not hold requests for the
    /// 20 second default: its client has its own short timeout (the verify POST is never retried).
    /// </summary>
    [Fact]
    public void CaptchaClient_HasAShortTimeout()
    {
        IConfiguration configuration = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(RepositoryPaths.Root, "src", "GSS.Api", "appsettings.json"))
            .Build();
        var client = configuration.GetSection(
            $"HttpResilience:Clients:{GSS.Infrastructure.Extensions.HttpClientRegistrationExtensions.CaptchaClientName}");

        TimeSpan total = TimeSpan.Parse(client["Timeout:Total"]!, System.Globalization.CultureInfo.InvariantCulture);
        TimeSpan attempt = TimeSpan.Parse(client["Timeout:Attempt"]!, System.Globalization.CultureInfo.InvariantCulture);
        total.Should().BeLessThanOrEqualTo(TimeSpan.FromSeconds(3));
        attempt.Should().BeLessThan(total);
    }

    /// <summary>
    /// A crowd behind one QR code shares an address: the per-address share-link limits leave room for it (the launch
    /// key partitions an anonymous save and form read, but link info and opening are keyed by address).
    /// </summary>
    [Fact]
    public void ShareLinkRateLimits_LeaveRoomForACrowdBehindOneAddress()
    {
        IConfiguration configuration = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(RepositoryPaths.Root, "src", "GSS.Api", "appsettings.json"))
            .Build();
        int Permits(string name) => configuration.GetSection("ApiPipeline:RateLimiting:Policies").GetChildren()
            .Single(p => p["Name"] == name).GetValue<int>("PermitLimit");

        Permits("share-link-open").Should().BeGreaterThanOrEqualTo(120);
        Permits("share-link-save").Should().BeGreaterThanOrEqualTo(60);
    }

    /// <summary>Database calls appear as spans: SQL Server's own ActivitySource is exported.</summary>
    [Fact]
    public void Tracing_ExportsDatabaseSpans()
    {
        IConfiguration configuration = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(RepositoryPaths.Root, "src", "GSS.Api", "appsettings.json"))
            .Build();

        configuration.GetValue<bool>("OpenTelemetryOptions:EnableSqlServerInstrumentation").Should().BeTrue();
    }

    /// <summary>Connection pool metrics (SqlClient's counters and the open path's waits, timeouts, circuit) are exported.</summary>
    [Fact]
    public void Metrics_ExportTheDatabaseMeter()
    {
        IConfiguration configuration = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(RepositoryPaths.Root, "src", "GSS.Api", "appsettings.json"))
            .Build();

        configuration.GetSection("OpenTelemetryOptions:Meters").Get<string[]>()
            .Should().Contain(GSS.Infrastructure.Helpers.DatabaseMetrics.MeterName);
    }

    /// <summary>
    /// Services call the cache without try/catch: Caching.NET logs and absorbs Redis, serialization and backplane
    /// failures, so a cache outage never fails a request or repeats an external call. That holds only while the
    /// ThrowOn* switches stay off, which UseDevelopmentDefaults() would turn on.
    /// </summary>
    [Fact]
    public void Caching_DegradesCacheFailuresInsteadOfThrowing()
    {
        string root = RepositoryPaths.Root;
        IConfiguration configuration = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(root, "src", "GSS.Api", "appsettings.json"))
            .Build();
        CachingOptions options = new();
        configuration.GetSection("CacheOptions").Bind(options);

        options.Resilience.ThrowOnDistributedCacheErrors.Should().BeFalse();
        options.Resilience.ThrowOnSerializationErrors.Should().BeFalse();
        options.Resilience.ThrowOnBackplaneErrors.Should().BeFalse();

        string[] offenders = [.. RepositoryPaths.SourceFiles()
            .Where(f => File.ReadAllText(f) is string code
                && (code.Contains("UseDevelopmentDefaults", StringComparison.Ordinal) || code.Contains("ThrowOn", StringComparison.Ordinal)))
            .Select(f => Path.GetRelativePath(root, f))];
        offenders.Should().BeEmpty(because: "cache failures must degrade, not throw");
    }

    /// <summary>
    /// The CAPTCHA secret comes only from the environment (Captcha__SecretKey); the tracked settings name the provider's
    /// verify endpoint and leave both keys blank, so a missing one fails startup instead of using a tracked value.
    /// </summary>
    [Fact]
    public void Captcha_KeysAreNeverTracked()
    {
        IConfiguration configuration = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(RepositoryPaths.Root, "src", "GSS.Api", "appsettings.json"))
            .Build();

        configuration["Captcha:VerifyUrl"].Should().Be("https://challenges.cloudflare.com/turnstile/v0/siteverify");
        configuration["Captcha:SecretKey"].Should().BeEmpty();
        configuration["Captcha:SiteKey"].Should().BeEmpty();
    }
}
