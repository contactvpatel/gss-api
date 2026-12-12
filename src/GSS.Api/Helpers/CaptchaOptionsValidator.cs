using GSS.Util;
using GSS.Util.Models;
using Microsoft.Extensions.Options;

namespace GSS.Api.Helpers;

/// <summary>
/// Refuses Cloudflare's Turnstile test keys outside Development and Testing: they make every CAPTCHA pass, so a public
/// link would be open to bots. Names the key at fault so startup fails with the setting to fix.
/// </summary>
public sealed class CaptchaOptionsValidator(IOptions<AppSettingModel> appSettings) : IValidateOptions<CaptchaOptions>
{
    /// <inheritdoc />
    public ValidateOptionsResult Validate(string? name, CaptchaOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        string environment = appSettings.Value.Environment;
        if (environment is AppSettingModel.Development or AppSettingModel.Testing)
        {
            return ValidateOptionsResult.Success;
        }

        List<string> failures = [];
        if (CaptchaTestKeys.IsTestSecret(options.SecretKey))
        {
            failures.Add($"{ConfigurationKeys.Captcha}:{nameof(CaptchaOptions.SecretKey)} is a Cloudflare Turnstile test secret, "
                + $"which accepts every token; set the real secret ({environment} needs a working CAPTCHA).");
        }

        if (CaptchaTestKeys.IsTestSiteKey(options.SiteKey))
        {
            failures.Add($"{ConfigurationKeys.Captcha}:{nameof(CaptchaOptions.SiteKey)} is a Cloudflare Turnstile test site key, "
                + $"whose widget always passes; set the real site key ({environment} needs a working CAPTCHA).");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
