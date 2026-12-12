using FluentAssertions;
using GSS.Api.Extensions.Core;
using GSS.UnitTests.Common;
using GSS.Util.Models;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace GSS.UnitTests.API.Extensions;

/// <summary>
/// SSO/MIS/ASM settings are validated at startup: each URL must be HTTPS to an external host, nested <c>Endpoint</c>
/// members run their attributes, and each path must be relative to the service URL.
/// </summary>
[Trait("Category", TestCategories.Unit)]
public class ServiceOptionsValidationTests
{
    /// <summary>Used to be checked only when the client was first built: every request 500ed while readiness passed.</summary>
    [Theory]
    [InlineData("SsoV2Service", "http://sso.example.com/api/")]
    [InlineData("SsoV2Service", "https://localhost/api/")]
    [InlineData("SsoV2Service", "https://10.0.0.5/api/")]
    [InlineData("SsoV2Service", "https://169.254.169.254/latest/")]
    [InlineData("SsoV2Service", "not a url")]
    [InlineData("MisService", "http://mis.example.com/api/v1/")]
    [InlineData("MisService", "https://192.168.1.10/api/v1/")]
    [InlineData("AsmService", "http://asm.example.com/api/v2/")]
    [InlineData("AsmService", "https://[::1]/api/v2/")]
    public void Url_NotExternalHttps_FailsNamingTheKey(string service, string url)
    {
        var settings = ValidSettings();
        settings[$"{service}:Url"] = url;

        Action act = service switch
        {
            "SsoV2Service" => () => Resolve<SsoV2ServiceOptions>(settings),
            "MisService" => () => Resolve<MisServiceOptions>(settings),
            _ => () => Resolve<AsmServiceOptions>(settings)
        };

        act.Should().Throw<OptionsValidationException>().WithMessage("*Url*HTTPS URL to an external host*");
    }

    [Fact]
    public void ValidSettings_Bind()
    {
        Resolve<SsoV2ServiceOptions>(ValidSettings()).Endpoint.Introspect.Should().Be("oauth2/introspect");
        Resolve<MisServiceOptions>(ValidSettings()).Endpoint.Department.Should().Be("Department");
        Resolve<AsmServiceOptions>(ValidSettings()).Endpoint.ApplicationSecurity.Should().Be("application-security");
    }

    [Theory]
    [InlineData("LegacySurveyEntry:SecretKey", "not-a-key", "*SecretKey*AES*")]
    [InlineData("LegacySurveyEntry:SecretKey", "AAAA", "*SecretKey*AES*")]
    [InlineData("LegacySurveyEntry:LaunchLifetime", "00:01:00", "*LaunchLifetime*")]
    public void LegacySurveyEntry_BadSetting_FailsNamingTheKey(string key, string value, string message)
    {
        var settings = ValidSettings();
        settings[key] = value;

        Action act = () => Resolve<LegacySurveyEntryOptions>(settings);

        act.Should().Throw<OptionsValidationException>().WithMessage(message);
    }

    [Fact]
    public void LegacySurveyEntry_Defaults_AreValid_AndAKeyIsAccepted()
    {
        var settings = ValidSettings();
        settings["LegacySurveyEntry:SecretKey"] = "AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8=";

        var options = Resolve<LegacySurveyEntryOptions>(settings);

        (options.Enabled, options.LaunchLifetime).Should().Be((false, TimeSpan.FromHours(12)));
    }

    [Fact]
    public void SurveyDropDowns_Defaults_AreValid_AndABlankListCodeFailsNamingTheKey()
    {
        var settings = ValidSettings();

        Resolve<SurveyDropDownOptions>(settings).PujyaSaintListCode.Should().Be("NA201");

        settings["SurveyDropDowns:PujyaSaintListCode"] = "";
        Action act = () => Resolve<SurveyDropDownOptions>(settings);
        act.Should().Throw<OptionsValidationException>().WithMessage("*PujyaSaintListCode*");
    }

    [Theory]
    [InlineData("http://27.116.48.86/ems.api/", "Hook/EventSurveyCompletion", "*Url*HTTPS URL to an external host*")]
    [InlineData("https://ems.example.com/api/", "/Hook/EventSurveyCompletion", "*Endpoint*relative*")]
    public void SurveyCallback_BadApplication_FailsNamingTheKey(string url, string endpoint, string message)
    {
        var settings = ValidSettings();
        settings["SurveyCallbacks:Applications:0:ApplicationId"] = "BAB84BB7-FAB3-4A1C-B6FD-7125C9E63500";
        settings["SurveyCallbacks:Applications:0:Url"] = url;
        settings["SurveyCallbacks:Applications:0:Endpoint"] = endpoint;

        Action act = () => Resolve<SurveyCallbackOptions>(settings);

        act.Should().Throw<OptionsValidationException>().WithMessage(message);
    }

    [Fact]
    public void SurveyCallback_ValidApplication_Binds()
    {
        var settings = ValidSettings();
        settings["SurveyCallbacks:Applications:0:ApplicationId"] = "BAB84BB7-FAB3-4A1C-B6FD-7125C9E63500";
        settings["SurveyCallbacks:Applications:0:Url"] = "https://ems.example.com/api/";
        settings["SurveyCallbacks:Applications:0:Endpoint"] = "Hook/EventSurveyCompletion";
        settings["SurveyCallbacks:Applications:0:Headers:x-baps-auth-app-id"] = "ems";

        var options = Resolve<SurveyCallbackOptions>(settings);

        options.Applications.Should().ContainSingle().Which.Headers.Should().ContainKey("x-baps-auth-app-id");
    }

    [Theory]
    [InlineData("/oauth2/introspect")]
    [InlineData("\\user\\validate\\token")]
    [InlineData("https://elsewhere.example.com/collect")]
    [InlineData("//elsewhere.example.com/collect")]
    public void SsoEndpoint_NotRelative_FailsNamingTheKey(string path)
    {
        var settings = ValidSettings();
        settings["SsoV2Service:Endpoint:Introspect"] = path;

        Action act = () => Resolve<SsoV2ServiceOptions>(settings);

        act.Should().Throw<OptionsValidationException>().WithMessage("*Endpoint.Introspect*relative*");
    }

    [Fact]
    public void MisEndpoint_LeadingSlash_Fails()
    {
        var settings = ValidSettings();
        settings["MisService:Endpoint:Role"] = "/Role";

        Action act = () => Resolve<MisServiceOptions>(settings);

        act.Should().Throw<OptionsValidationException>().WithMessage("*Endpoint.Role*");
    }

    [Fact]
    public void AsmEndpoint_LeadingSlash_Fails()
    {
        var settings = ValidSettings();
        settings["AsmService:Endpoint:ApplicationSecurity"] = "/application-security";

        Action act = () => Resolve<AsmServiceOptions>(settings);

        act.Should().Throw<OptionsValidationException>().WithMessage("*Endpoint.ApplicationSecurity*");
    }

    [Fact]
    public void AsmDepartmentAccessEndpoint_LeadingSlash_Fails()
    {
        var settings = ValidSettings();
        settings["AsmService:Endpoint:DepartmentAccess"] = "/department-access";

        Action act = () => Resolve<AsmServiceOptions>(settings);

        act.Should().Throw<OptionsValidationException>().WithMessage("*Endpoint.DepartmentAccess*");
    }

    [Theory]
    [InlineData("api/v1/sso")]
    [InlineData("//elsewhere/api")]
    [InlineData("/api/v1/sso; Domain=evil")]
    [InlineData("/api/v1 sso")]
    public void SsoRefreshCookiePath_NotAClean_AbsolutePath_FailsNamingTheKey(string path)
    {
        var settings = ValidSettings();
        settings["SsoV2Service:RefreshCookiePath"] = path;

        Action act = () => Resolve<SsoV2ServiceOptions>(settings);

        act.Should().Throw<OptionsValidationException>().WithMessage("*RefreshCookiePath*");
    }

    [Fact]
    public void SsoRefreshCookiePath_DefaultsToTheApiRoute_AndBindsAGatewayPrefix()
    {
        Resolve<SsoV2ServiceOptions>(ValidSettings()).RefreshCookiePath.Should().Be("/api/v1/sso");

        var settings = ValidSettings();
        settings["SsoV2Service:RefreshCookiePath"] = "/gss/api/v1/sso";
        Resolve<SsoV2ServiceOptions>(settings).RefreshCookiePath.Should().Be("/gss/api/v1/sso");
    }

    /// <summary>[Required] on nested endpoint members used to be skipped by ValidateDataAnnotations.</summary>
    [Fact]
    public void SsoEndpoint_Missing_Fails()
    {
        var settings = ValidSettings();
        settings.Remove("SsoV2Service:Endpoint:Revoke");

        Action act = () => Resolve<SsoV2ServiceOptions>(settings);

        act.Should().Throw<OptionsValidationException>().WithMessage("*Endpoint.Revoke*");
    }

    /// <summary>
    /// A missing or blank app credential used to pass startup: every MIS/ASM call then went out without it, got 401 and
    /// answered 502. The message names the key, never a value.
    /// </summary>
    [Theory]
    [InlineData("MisService", "AuthAppId", null)]
    [InlineData("MisService", "AuthAppSecret", "")]
    [InlineData("MisService", "AuthAppSecret", "   ")]
    [InlineData("AsmService", "AuthAppId", "")]
    [InlineData("AsmService", "AuthAppSecret", null)]
    public void AppCredential_MissingOrBlank_FailsNamingTheKey(string service, string key, string? value)
    {
        var settings = ValidSettings();
        if (value is null)
        {
            settings.Remove($"{service}:Headers:{key}");
        }
        else
        {
            settings[$"{service}:Headers:{key}"] = value;
        }

        Action act = service == "MisService" ? () => Resolve<MisServiceOptions>(settings) : () => Resolve<AsmServiceOptions>(settings);

        act.Should().Throw<OptionsValidationException>().WithMessage($"*Headers.{key}*")
            .Which.Message.Should().NotContain("secret");
    }

    [Fact]
    public void Captcha_Defaults_ToTurnstile_AndBindsTheKeys()
    {
        var settings = ValidSettings();
        settings["Captcha:SiteKey"] = "site-key";
        settings["Captcha:SecretKey"] = "captcha-secret";

        var options = Resolve<CaptchaOptions>(settings);

        (options.VerifyUrl, options.SiteKey, options.SecretKey)
            .Should().Be(("https://challenges.cloudflare.com/turnstile/v0/siteverify", "site-key", "captcha-secret"));
    }

    [Fact]
    public void Captcha_TurnstileTestKeys_FailStartupOutsideDevelopmentAndTesting_NamingTheKey()
    {
        var settings = ValidSettings();
        settings["AppSettings:Environment"] = "Production";
        settings["Captcha:SiteKey"] = "1x00000000000000000000AA";
        settings["Captcha:SecretKey"] = "1x0000000000000000000000000000000AA";

        Action act = () => Resolve<CaptchaOptions>(settings);

        act.Should().Throw<OptionsValidationException>().WithMessage("*Captcha:SecretKey*").And.Message.Should().Contain("Captcha:SiteKey");
        settings["AppSettings:Environment"] = "Testing";
        Resolve<CaptchaOptions>(settings).SecretKey.Should().StartWith("1x");
    }

    /// <summary>A missing key fails startup naming it, never showing a value.</summary>
    [Theory]
    [InlineData("SiteKey", null, "*SiteKey*")]
    [InlineData("SecretKey", null, "*SecretKey*")]
    [InlineData("SecretKey", "", "*SecretKey*")]
    [InlineData("VerifyUrl", "http://challenges.cloudflare.com/turnstile/v0/siteverify", "*VerifyUrl*HTTPS URL to an external host*")]
    [InlineData("VerifyUrl", "https://127.0.0.1/siteverify", "*VerifyUrl*HTTPS URL to an external host*")]
    [InlineData("VerifyUrl", "", "*VerifyUrl*")]
    public void Captcha_BadSetting_FailsNamingTheKey(string key, string? value, string message)
    {
        var settings = ValidSettings();
        settings["Captcha:SiteKey"] = "site-key";
        settings["Captcha:SecretKey"] = "sentinel-captcha-secret";
        if (value is null)
        {
            settings.Remove($"Captcha:{key}");
        }
        else
        {
            settings[$"Captcha:{key}"] = value;
        }

        Action act = () => Resolve<CaptchaOptions>(settings);

        act.Should().Throw<OptionsValidationException>().WithMessage(message)
            .Which.Message.Should().NotContain("sentinel-captcha-secret");
    }

    private static T Resolve<T>(Dictionary<string, string?> settings)
        where T : class
    {
        IConfiguration configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        ServiceCollection services = new();
        services.ConfigureApplicationSettings(configuration);
        using var provider = services.BuildServiceProvider();
        return provider.GetRequiredService<IOptions<T>>().Value;
    }

    private static Dictionary<string, string?> ValidSettings()
    {
        return new Dictionary<string, string?>
        {
            ["AppSettings:ApplicationName"] = "GSS API",
            ["AppSettings:ApplicationVersion"] = "1.0.0",
            ["AppSettings:Environment"] = "Development",
            ["SsoV2Service:Issuer"] = "https://sso.example.com",
            ["SsoV2Service:ClientId"] = "client",
            ["SsoV2Service:ClientSecret"] = "secret",
            ["SsoV2Service:RedirectUri"] = "http://localhost:4200/auth/callback",
            ["SsoV2Service:Url"] = "https://sso.example.com/api/",
            ["SsoV2Service:Endpoint:Introspect"] = "oauth2/introspect",
            ["SsoV2Service:Endpoint:Token"] = "oauth2/token",
            ["SsoV2Service:Endpoint:Revoke"] = "oauth2/revoke",
            ["MisService:Url"] = "https://mis.example.com/api/v1/",
            ["MisService:Headers:AuthAppId"] = "mis-app",
            ["MisService:Headers:AuthAppSecret"] = "mis-secret",
            ["MisService:Endpoint:GeoLevel"] = "Division/GeoLevel",
            ["MisService:Endpoint:Department"] = "Department",
            ["MisService:Endpoint:Entity"] = "Entity",
            ["MisService:Endpoint:EntityType"] = "Division/EntityType",
            ["MisService:Endpoint:EntityChildren"] = "Entity/Children",
            ["MisService:Endpoint:RoleType"] = "Division/RoleType",
            ["MisService:Endpoint:Role"] = "Role",
            ["MisService:Endpoint:Position"] = "Position",
            ["MisService:Endpoint:PersonPosition"] = "Person/Position",
            ["MisService:Endpoint:PersonList"] = "PersonList/GetPersonIds",
            ["MisService:Endpoint:PersonProfile"] = "Person/Profile",
            ["LegacySurveyEntry:DefaultApplicationId"] = "E4E2E4C7-856E-4881-8C1C-4F90CB01DEDA",
            ["AsmService:Url"] = "https://asm.example.com/api/v2/",
            ["AsmService:Headers:AuthAppId"] = "asm-app",
            ["AsmService:Headers:AuthAppSecret"] = "asm-secret",
            ["AsmService:Endpoint:ApplicationSecurity"] = "application-security",
            ["AsmService:Endpoint:DepartmentAccess"] = "department-access"
        };
    }
}
