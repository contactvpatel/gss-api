using System.Net;
using System.Text;
using FluentAssertions;
using GSS.Core.Interfaces.Services;
using GSS.Infrastructure.Extensions;
using GSS.Infrastructure.Helpers;
using GSS.Infrastructure.Interfaces;
using GSS.UnitTests.Common;
using GSS.Util.Models;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;

namespace GSS.UnitTests.Infrastructure.Extensions;

/// <summary>
/// App credentials are client defaults set once at registration: every MIS/ASM request carries each one exactly once,
/// and services add only per-call headers.
/// </summary>
[Trait("Category", TestCategories.Unit)]
public class HttpClientRegistrationTests
{
    private readonly CapturingHandler _handler = new();

    private ServiceProvider BuildServices(
        string misUrl = "https://mis.example.com/api/v1/", string misAppSecret = "mis-secret", string environment = AppSettingModel.QA)
    {
        ServiceCollection services = new();
        services.AddLogging();
        services.AddSingleton(Options.Create(new AppSettingModel
        {
            ApplicationName = "gss-api",
            ApplicationVersion = "1.2.3",
            Environment = environment
        }));
        // Registered by AddInfrastructure's data access; the HTTP services check it for an open transaction.
        services.AddSingleton(Mock.Of<IDapperTransactionManager>()); // an instance: the container never disposes it
        services.AddSingleton(Options.Create(new SsoV2ServiceOptions { Url = "https://sso.example.com/api/" }));
        services.AddSingleton(Options.Create(new MisServiceOptions
        {
            Url = misUrl,
            Headers = new MisServiceHeaders { AuthAppId = "mis-id", AuthAppSecret = misAppSecret },
            Endpoint = new MisServiceEndpoints { Department = "Department" }
        }));
        services.AddSingleton(Options.Create(new AsmServiceOptions
        {
            Url = "https://asm.example.com/api/v2/",
            Headers = new AsmServiceHeaders { AuthAppId = "asm-id", AuthAppSecret = "asm-secret" },
            Endpoint = new AsmServiceEndpoints { ApplicationSecurity = "application-security", DepartmentAccess = "department-access" }
        }));
        services.AddSingleton(Options.Create(new CaptchaOptions
        {
            VerifyUrl = "https://captcha.example.com/turnstile/v0/siteverify",
            SiteKey = "site",
            SecretKey = "captcha-secret"
        }));
        services.AddInfrastructureHttpClients(new ConfigurationBuilder().Build());
        services.ConfigureHttpClientDefaults(builder => builder.ConfigurePrimaryHttpMessageHandler(() => _handler));
        return services.BuildServiceProvider();
    }

    [Fact]
    public async Task MisRequest_CarriesEachAppCredentialOnce()
    {
        using var provider = BuildServices();

        await provider.GetRequiredService<IMisService>().GetDepartmentsAsync();

        var request = _handler.Requests.Should().ContainSingle().Subject;
        request.RequestUri.Should().Be(new Uri("https://mis.example.com/api/v1/Department"));
        request.Headers.GetValues(HttpHeaderNames.MisAuthAppId).Should().Equal("mis-id");
        request.Headers.GetValues(HttpHeaderNames.MisAuthAppSecret).Should().Equal("mis-secret");
    }

    /// <summary>Without the trailing slash, "Department" would resolve to /api/Department (the "v1" segment dropped).</summary>
    [Theory]
    [InlineData("https://mis.example.com/api/v1")]
    [InlineData("https://mis.example.com/api/v1/")]
    public async Task BaseUrl_WithOrWithoutTrailingSlash_KeepsItsFullPath(string misUrl)
    {
        using var provider = BuildServices(misUrl);

        await provider.GetRequiredService<IMisService>().GetDepartmentsAsync();

        _handler.Requests.Should().ContainSingle().Which.RequestUri.Should().Be(new Uri("https://mis.example.com/api/v1/Department"));
    }

    [Fact]
    public async Task AsmRequest_CarriesEachAppCredentialOnce_PlusTheUsersToken()
    {
        using var provider = BuildServices();

        await provider.GetRequiredService<IAsmService>().GetApplicationSecurityAsync("user-token");

        var request = _handler.Requests.Should().ContainSingle().Subject;
        request.Headers.GetValues(HttpHeaderNames.AsmAuthAppId).Should().Equal("asm-id");
        request.Headers.GetValues(HttpHeaderNames.AsmAuthAppSecret).Should().Equal("asm-secret");
        request.Headers.Authorization!.ToString().Should().Be("user-token");
    }

    /// <summary>
    /// The BAPS API gateway answers 403 "Forbidden" to a request without a User-Agent, and HttpClient sends none by
    /// default, so every outbound client names the app and environment (asm-api's format; the version from UAT up).
    /// </summary>
    [Theory]
    [InlineData(AppSettingModel.Development, "gss-api/Development")]
    [InlineData(AppSettingModel.QA, "gss-api/QA")]
    [InlineData(AppSettingModel.UAT, "gss-api/UAT (1.2.3)")]
    [InlineData(AppSettingModel.Production, "gss-api/Production (1.2.3)")]
    public async Task OutboundRequest_CarriesTheAppsUserAgent(string environment, string expected)
    {
        using var provider = BuildServices(environment: environment);

        await provider.GetRequiredService<IAsmService>().GetApplicationSecurityAsync("user-token");
        await provider.GetRequiredService<IMisService>().GetDepartmentsAsync();

        _handler.Requests.Should().HaveCount(2).And.AllSatisfy(request =>
            request.Headers.UserAgent.ToString().Should().Be(expected));
    }

    /// <summary>
    /// The CAPTCHA client posts to the configured verify URL as given (no base address, so no trailing slash is added),
    /// with the app's User-Agent and no BAPS app credentials; the provider is not a BAPS service, so the caller's
    /// correlation ID is not forwarded to it.
    /// </summary>
    [Fact]
    public async Task CaptchaRequest_GoesToTheVerifyUrl_WithTheUserAgent_AndNoAppCredentials()
    {
        using var provider = BuildServices();

        await provider.GetRequiredService<ICaptchaVerifier>().VerifyAsync("token", null, CancellationToken.None);

        var request = _handler.Requests.Should().ContainSingle().Subject;
        request.RequestUri.Should().Be(new Uri("https://captcha.example.com/turnstile/v0/siteverify"));
        request.Headers.UserAgent.ToString().Should().Be("gss-api/QA");
        request.Headers.Contains(HttpHeaderNames.MisAuthAppId).Should().BeFalse();
        request.Headers.Contains(HttpHeaderNames.AsmAuthAppId).Should().BeFalse();
        HttpClientRegistrationExtensions.CorrelatedClientNames.Should().NotContain(HttpClientRegistrationExtensions.CaptchaClientName);
    }

    /// <summary>Startup validation already requires an external HTTPS URL; registration checks it again, naming the key.</summary>
    [Fact]
    public void CaptchaVerifyUrl_NotExternalHttps_FailsWhenTheClientIsBuilt()
    {
        ServiceCollection services = new();
        services.AddLogging();
        services.AddSingleton(Options.Create(new AppSettingModel { ApplicationName = "gss-api", Environment = AppSettingModel.QA }));
        services.AddSingleton(Mock.Of<IDapperTransactionManager>());
        services.AddSingleton(Options.Create(new CaptchaOptions { VerifyUrl = "https://10.0.0.5/siteverify", SiteKey = "s", SecretKey = "k" }));
        services.AddInfrastructureHttpClients(new ConfigurationBuilder().Build());
        using var provider = services.BuildServiceProvider();

        Action act = () => provider.GetRequiredService<ICaptchaVerifier>();

        act.Should().Throw<InvalidOperationException>().WithMessage("*Captcha:VerifyUrl*");
    }

    /// <summary>A blank credential that got past validation fails the client, naming the key, instead of being left out.</summary>
    [Fact]
    public void BlankAppCredential_FailsWhenTheClientIsBuilt()
    {
        using var provider = BuildServices(misAppSecret: " ");

        Action act = () => provider.GetRequiredService<IMisService>();

        act.Should().Throw<InvalidOperationException>().WithMessage("MisService:Headers:AuthAppSecret is not configured.");
    }

    /// <summary>Records each request after HttpClient has merged its default headers.</summary>
    private sealed class CapturingHandler : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"succeeded":true,"data":[]}""", Encoding.UTF8, "application/json")
            });
        }
    }
}
