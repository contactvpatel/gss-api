using System.ComponentModel.DataAnnotations;
using GSS.Util.Validation;

namespace GSS.Util.Models;

/// <summary>
/// Host applications told when a survey is completed (the legacy <c>SurveyCallBackApplication</c> list): EMS and ERS
/// receive the same <c>EventSurveyCompletion</c> request the old MVC app sent.
/// </summary>
public class SurveyCallbackOptions : IValidatableObject
{
    /// <summary>The hosts, by application ID. Empty sends no callback (logged).</summary>
    public List<SurveyCallbackApplication> Applications { get; set; } = [];

    /// <summary>How long the save waits for the first delivery before leaving it to the outbox.</summary>
    public TimeSpan InlineTimeout { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>Deliveries tried per completion before it is given up (and logged as an error).</summary>
    [Range(1, 100)]
    public int MaxAttempts { get; set; } = 12;

    /// <summary>Validates each application and that no application ID appears twice.</summary>
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        for (int i = 0; i < Applications.Count; i++)
        {
            foreach (var result in NestedValidation.Validate(Applications[i], $"{nameof(Applications)}[{i}]"))
            {
                yield return result;
            }
        }

        var duplicate = Applications.GroupBy(a => a.ApplicationId).FirstOrDefault(g => g.Count() > 1);
        if (duplicate is not null)
        {
            yield return new ValidationResult(
                $"Application {duplicate.Key} is listed more than once.", [nameof(Applications)]);
        }

        if (InlineTimeout <= TimeSpan.Zero || InlineTimeout > TimeSpan.FromSeconds(30))
        {
            yield return new ValidationResult("InlineTimeout must be between 0 and 30 seconds.", [nameof(InlineTimeout)]);
        }
    }
}

/// <summary>One host application's completion hook.</summary>
public class SurveyCallbackApplication
{
    /// <summary>The application ID responses carry (the URL's <c>aid</c>, or the default).</summary>
    [Required]
    public Guid ApplicationId { get; set; }

    /// <summary>Base URL of the host's API: HTTPS to an external host.</summary>
    [Required]
    [ExternalHttpsUrl]
    public string Url { get; set; } = string.Empty;

    /// <summary>Path of the hook under <see cref="Url"/>, e.g. <c>Hook/EventSurveyCompletion</c>.</summary>
    [Required]
    [RelativePath]
    public string Endpoint { get; set; } = string.Empty;

    /// <summary>Headers sent with every call (the host's app id and secret). Values come from the environment.</summary>
    public Dictionary<string, string> Headers { get; set; } = [];
}
