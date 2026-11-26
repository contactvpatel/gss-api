namespace GSS.Business.DTOs;

/// <summary>
/// The values of every survey picker, each list in display order.
/// </summary>
public sealed record SurveyLookupsDto
{
    /// <summary>Assignment types.</summary>
    public IReadOnlyList<SurveyCodeDto> AssignmentTypes { get; init; } = [];

    /// <summary>Anonymity options.</summary>
    public IReadOnlyList<SurveyCodeDto> AnonymousTypes { get; init; } = [];

    /// <summary>Primary languages.</summary>
    public IReadOnlyList<SurveyCodeDto> Languages { get; init; } = [];

    /// <summary>Schedule frequencies.</summary>
    public IReadOnlyList<SurveyCodeDto> FrequencyTypes { get; init; } = [];

    /// <summary>Owner types.</summary>
    public IReadOnlyList<SurveyCodeDto> OwnerTypes { get; init; } = [];

    /// <summary>Field rule actions.</summary>
    public IReadOnlyList<SurveyCodeDto> Actions { get; init; } = [];

    /// <summary>Field rule match types.</summary>
    public IReadOnlyList<SurveyCodeDto> LogicalOperators { get; init; } = [];

    /// <summary>Field rule comparisons.</summary>
    public IReadOnlyList<SurveyCodeDto> ComparisonOperators { get; init; } = [];
}
