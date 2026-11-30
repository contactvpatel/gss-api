namespace GSS.Business.DTOs;

/// <summary>
/// The thank-you page as saved from the Design step. Its translations are set in the Languages step and kept as stored.
/// </summary>
public sealed record SaveSurveyThankYouDto
{
    /// <summary>Heading (required, at most 120 characters).</summary>
    public string Heading { get; init; } = string.Empty;

    /// <summary>Message under the heading (at most 1000 characters); line breaks are kept.</summary>
    public string Message { get; init; } = string.Empty;

    /// <summary>Picture above the heading: none, check or header.</summary>
    public string Picture { get; init; } = string.Empty;

    /// <summary>True to show a Close button.</summary>
    public bool ShowClose { get; init; }
}
