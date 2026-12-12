using GSS.Api.Helpers;
using GSS.Util;
using GSS.Util.Models;
using Microsoft.Extensions.Options;

namespace GSS.Api.Extensions.Core;

/// <summary>
/// Options binding and startup validation. Sources are the framework defaults (appsettings.json, user secrets,
/// env vars <c>Section__Key</c>, command line); keep that chain, rebuilding it drops providers and test overrides.
/// </summary>
public static class ConfigurationExtensions
{
    /// <summary>Binds each options type and validates it at startup.</summary>
    public static void ConfigureApplicationSettings(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<AppSettingModel>()
            .Bind(configuration.GetSection(ConfigurationKeys.AppSettings))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddOptions<SsoV2ServiceOptions>()
            .Bind(configuration.GetSection(ConfigurationKeys.SsoV2Service))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddOptions<MisServiceOptions>()
            .Bind(configuration.GetSection(ConfigurationKeys.MisService))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddOptions<AsmServiceOptions>()
            .Bind(configuration.GetSection(ConfigurationKeys.AsmService))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddOptions<LegacySurveyEntryOptions>()
            .Bind(configuration.GetSection(ConfigurationKeys.LegacySurveyEntry))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        // The UI base URL may be local in Development and Testing only (needs the environment, so a validator).
        services.AddSingleton<IValidateOptions<ShareLinkOptions>, ShareLinkOptionsValidator>();
        services.AddOptions<ShareLinkOptions>()
            .Bind(configuration.GetSection(ConfigurationKeys.ShareLinks))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        // Cloudflare's always-pass test keys only in Development and Testing (needs the environment, so a validator).
        services.AddSingleton<IValidateOptions<CaptchaOptions>, CaptchaOptionsValidator>();
        services.AddOptions<CaptchaOptions>()
            .Bind(configuration.GetSection(ConfigurationKeys.Captcha))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddOptions<SurveyDropDownOptions>()
            .Bind(configuration.GetSection(ConfigurationKeys.SurveyDropDowns))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddOptions<SurveyCallbackOptions>()
            .Bind(configuration.GetSection(ConfigurationKeys.SurveyCallbacks))
            .ValidateDataAnnotations()
            .ValidateOnStart();
    }
}
