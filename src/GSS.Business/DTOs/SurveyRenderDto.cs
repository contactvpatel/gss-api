namespace GSS.Business.DTOs;

/// <summary>
/// Everything one survey needs to be drawn as people answering it see it, in one response: its name, questions and
/// layout, section names, active field rules and the codes they use, and its design and thank-you page.
/// </summary>
public sealed record SurveyRenderDto
{
    /// <summary>Survey ID.</summary>
    public int SurveyId { get; init; }

    /// <summary>Shown at the top of the survey.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>Shown under the name.</summary>
    public string Description { get; init; } = string.Empty;

    /// <summary>One section at a time, with Back and Next; else every section at once.</summary>
    public bool ShowSectionsAsSteps { get; init; }

    /// <summary>The questions, in layout order.</summary>
    public IReadOnlyList<SurveyQuestionDto> Questions { get; init; } = [];

    /// <summary>The sections the questions are in.</summary>
    public IReadOnlyList<SurveyRenderSectionDto> Sections { get; init; } = [];

    /// <summary>The field rules that are switched on.</summary>
    public IReadOnlyList<SurveyFieldRuleDto> FieldRules { get; init; } = [];

    /// <summary>The codes the field rules use.</summary>
    public SurveyRuleLookupsDto RuleLookups { get; init; } = new();

    /// <summary>The survey's design: the GSS default design when it was never saved.</summary>
    public SurveyDesignDto Design { get; init; } = new();
}

/// <summary>A section's name and description, as a survey shows them.</summary>
public sealed record SurveyRenderSectionDto
{
    /// <summary>Section ID.</summary>
    public int SectionId { get; init; }

    /// <summary>Shown above the section's questions.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>Shown under the name; null for none.</summary>
    public string? Description { get; init; }
}

/// <summary>The codes field rules are made of.</summary>
public sealed record SurveyRuleLookupsDto
{
    /// <summary>Field rule actions.</summary>
    public IReadOnlyList<SurveyCodeDto> Actions { get; init; } = [];

    /// <summary>Field rule match types.</summary>
    public IReadOnlyList<SurveyCodeDto> LogicalOperators { get; init; } = [];

    /// <summary>Field rule comparisons.</summary>
    public IReadOnlyList<SurveyCodeDto> ComparisonOperators { get; init; } = [];
}
