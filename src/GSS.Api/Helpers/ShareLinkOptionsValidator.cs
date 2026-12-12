using GSS.Util;
using GSS.Util.Models;
using GSS.Util.Validation;
using Microsoft.Extensions.Options;

namespace GSS.Api.Helpers;

/// <summary>
/// Checks the survey UI's base URL: blank, or HTTPS to an external host. Development and Testing also take any absolute
/// http or https URL (a local UI runs at <c>https://localhost:4200</c>); the URL only builds the links shown to managers.
/// </summary>
public sealed class ShareLinkOptionsValidator(IOptions<AppSettingModel> appSettings) : IValidateOptions<ShareLinkOptions>
{
    /// <inheritdoc />
    public ValidateOptionsResult Validate(string? name, ShareLinkOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        string url = options.UiBaseUrl;
        if (string.IsNullOrWhiteSpace(url) || UrlValidator.IsValidExternalUrl(url, out _))
        {
            return ValidateOptionsResult.Success;
        }

        string environment = appSettings.Value.Environment;
        if (environment is AppSettingModel.Development or AppSettingModel.Testing
            && Uri.TryCreate(url, UriKind.Absolute, out Uri? uri)
            && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp))
        {
            return ValidateOptionsResult.Success;
        }

        return ValidateOptionsResult.Fail(
            $"{ConfigurationKeys.ShareLinks}:{nameof(ShareLinkOptions.UiBaseUrl)} must be blank or an HTTPS URL to an external host "
            + "(not localhost or a private IP; Development and Testing also accept a local http or https URL).");
    }
}
