namespace GSS.Business.DTOs;

/// <summary>
/// A survey's response summary: how many responses it has, when the last was saved, and per question how it was
/// answered.
/// </summary>
public sealed record SurveyResultsSummaryDto
{
    /// <summary>The survey.</summary>
    public int SurveyId { get; init; }

    /// <summary>Saved responses.</summary>
    public int ResponseCount { get; init; }

    /// <summary>When the newest response was last saved; null without responses.</summary>
    public DateTime? LastResponseAt { get; init; }

    /// <summary>The survey's questions, in survey order.</summary>
    public IReadOnlyList<SurveyResultQuestionDto> Questions { get; init; } = [];
}

/// <summary>How one question was answered. Which members are filled depends on its kind.</summary>
public sealed record SurveyResultQuestionDto
{
    /// <summary>Unique identifier of the question on this survey.</summary>
    public int SurveyTemplateId { get; init; }

    /// <summary>The question.</summary>
    public int QuestionId { get; init; }

    /// <summary>Question text.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>Question type name.</summary>
    public string QuestionTypeName { get; init; } = string.Empty;

    /// <summary>Section the question is shown under; null for none.</summary>
    public int? SectionId { get; init; }

    /// <summary>The section's name; null for none.</summary>
    public string? SectionName { get; init; }

    /// <summary>Responses that answered the question (for a star rating, with at least one star).</summary>
    public int AnsweredCount { get; init; }

    /// <summary>
    /// How the answers are summarised: Choice, Scale, MultiChoice, Switch, Stars, Ranking, Number, Text, Consent,
    /// Signature, External or Other.
    /// </summary>
    public string Kind { get; init; } = string.Empty;

    /// <summary>
    /// Choice, Scale, MultiChoice, Switch and External: the options with their counts. Offered options come first in
    /// display order, then answered options no longer offered. External: the 10 most chosen.
    /// </summary>
    public IReadOnlyList<SurveyResultOptionDto> Options { get; init; } = [];

    /// <summary>External: answers outside the options listed.</summary>
    public int OtherCount { get; init; }

    /// <summary>Stars: the average and the count per number of stars; null for other kinds.</summary>
    public SurveyResultStarsDto? Stars { get; init; }

    /// <summary>Ranking: each option's average position, best first.</summary>
    public IReadOnlyList<SurveyResultRankDto> Ranking { get; init; } = [];

    /// <summary>Number: the average, lowest and highest of the answers that are numbers; null without any.</summary>
    public SurveyResultNumbersDto? Numbers { get; init; }

    /// <summary>Currency: the ISO 4217 code of the amounts; null for other types.</summary>
    public string? CurrencyCode { get; init; }

    /// <summary>Number: the decimal places to show (0 for a whole number); null for other kinds.</summary>
    public int? DecimalPlaces { get; init; }

    /// <summary>Number and Text: up to 5 newest answers, newest first, each cut to 200 characters.</summary>
    public IReadOnlyList<string> Latest { get; init; } = [];
}

/// <summary>An option and how many responses chose it.</summary>
public sealed record SurveyResultOptionDto
{
    /// <summary>The option (or the organization or person of an external drop down).</summary>
    public int ResponseId { get; init; }

    /// <summary>The option's text; the ID after a number sign when it has no name.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>Responses that chose it.</summary>
    public int Count { get; init; }

    /// <summary>False for an option the question no longer offers.</summary>
    public bool Offered { get; init; }
}

/// <summary>A star rating's answers.</summary>
public sealed record SurveyResultStarsDto
{
    /// <summary>The average number of stars, to 2 places; 0 without answers.</summary>
    public decimal Average { get; init; }

    /// <summary>Responses per number of stars, from 1 star to the question's most.</summary>
    public IReadOnlyList<int> Distribution { get; init; } = [];
}

/// <summary>An option's average position in a ranking.</summary>
public sealed record SurveyResultRankDto
{
    /// <summary>The option.</summary>
    public int ResponseId { get; init; }

    /// <summary>The option's text.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>The average position, 1 = first, to 2 places.</summary>
    public decimal AveragePosition { get; init; }
}

/// <summary>The statistics of a number question's answers.</summary>
public sealed record SurveyResultNumbersDto
{
    /// <summary>The average.</summary>
    public decimal Average { get; init; }

    /// <summary>The lowest answer.</summary>
    public decimal Min { get; init; }

    /// <summary>The highest answer.</summary>
    public decimal Max { get; init; }
}
