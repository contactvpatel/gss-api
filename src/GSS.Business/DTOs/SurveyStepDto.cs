namespace GSS.Business.DTOs;

/// <summary>
/// One step of a survey's wizard.
/// </summary>
public sealed record SurveyStepDto
{
    /// <summary>The step: basicInfo, questions, rules, languages, schedule, owners, coverage or design.</summary>
    public string Key { get; init; } = string.Empty;

    /// <summary>False for a step this survey does not have.</summary>
    public bool Applicable { get; init; }

    /// <summary>True when an issue of this step prevents publishing.</summary>
    public bool BlocksPublishing { get; init; }

    /// <summary>complete, incomplete (it has issues) or optional (nothing to do).</summary>
    public string Status { get; init; } = string.Empty;

    /// <summary>What is missing or wrong.</summary>
    public IReadOnlyList<string> Issues { get; init; } = [];
}
