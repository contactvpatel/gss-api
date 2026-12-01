using System.ComponentModel.DataAnnotations;

namespace GSS.Util.Models;

/// <summary>
/// Settings of the legacy survey entry: the anonymous endpoints that answer the old-style survey links EMS and ERS put
/// in their iframes (gss-ui <c>/embed/legacy/{id}</c> and <c>/embed/legacy/encrypted/{id}</c>), so the old MVC page can
/// be retired with only the hosts' <c>Gss:SurveyUrl</c> changed. Deleted with the legacy entry.
/// </summary>
public class LegacySurveyEntryOptions : IValidatableObject
{
    /// <summary>The anonymous endpoint answers only when true; otherwise every launch request is a 404.</summary>
    public bool Enabled { get; set; }

    /// <summary>
    /// The AES key ERS encrypts its survey query strings with, Base64 (16, 24 or 32 bytes). Set through the environment
    /// only; blank refuses encrypted URLs.
    /// </summary>
    public string? SecretKey { get; set; }

    /// <summary>The application a response belongs to when the URL names none (legacy <c>DefaultSurveyResponseApplicationId</c>).</summary>
    [Required]
    public Guid DefaultApplicationId { get; set; }

    /// <summary>Surveys whose text boxes are filled from the URL's <c>familyinfo</c> (legacy <c>FamilyInfoSurveyIds</c>).</summary>
    public List<int> FamilyInfoSurveyIds { get; set; } = [];

    /// <summary>How long a launch lasts. The page asks for a new one from the same URL when it runs out.</summary>
    public TimeSpan LaunchLifetime { get; set; } = TimeSpan.FromHours(12);

    /// <summary>Checks the key and the lifetime.</summary>
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (!string.IsNullOrWhiteSpace(SecretKey) && !IsAesKey(SecretKey))
        {
            yield return new ValidationResult(
                "SecretKey must be Base64 of a 16, 24 or 32 byte AES key.", [nameof(SecretKey)]);
        }

        if (LaunchLifetime < TimeSpan.FromMinutes(5) || LaunchLifetime > TimeSpan.FromDays(2))
        {
            yield return new ValidationResult(
                "LaunchLifetime must be between 5 minutes and 2 days.", [nameof(LaunchLifetime)]);
        }
    }

    private static bool IsAesKey(string value)
    {
        Span<byte> buffer = stackalloc byte[64];
        return Convert.TryFromBase64String(value.Trim(), buffer, out int length) && length is 16 or 24 or 32;
    }
}
