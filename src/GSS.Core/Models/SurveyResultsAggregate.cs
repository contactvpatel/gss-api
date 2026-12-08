namespace GSS.Core.Models;

/// <summary>
/// What to aggregate for a survey's response summary: the survey, plus the questions each value-based aggregate runs
/// for. Option counts (<c>ResponseId</c>) and answered counts run for every question of the survey.
/// </summary>
/// <param name="SurveyId">The survey.</param>
/// <param name="ValueCountQuestionIds">Questions whose answers are counted by value (Single Checkbox, Rating Star).</param>
/// <param name="ListQuestionIds">Questions whose answer is a comma list of option IDs (Multiple CheckBox).</param>
/// <param name="RankingQuestionIds">Questions whose answer is an ordered comma list of option IDs (Ranking).</param>
/// <param name="NumberQuestionIds">Questions whose answers are numbers (Number, Decimal, Currency).</param>
/// <param name="LatestQuestionIds">Questions whose newest typed answers are listed.</param>
public sealed record SurveyResultsQuery(
    int SurveyId,
    IReadOnlyList<int> ValueCountQuestionIds,
    IReadOnlyList<int> ListQuestionIds,
    IReadOnlyList<int> RankingQuestionIds,
    IReadOnlyList<int> NumberQuestionIds,
    IReadOnlyList<int> LatestQuestionIds);

/// <summary>
/// A survey's answers added up (<c>dbo.SurveyResponse</c> and <c>dbo.SurveyResponseAnswer</c>, active rows only).
/// </summary>
public sealed class SurveyResultsAggregate
{
    /// <summary>Active responses of the survey.</summary>
    public int ResponseCount { get; set; }

    /// <summary>The newest response's last update, as stored; null without responses.</summary>
    public DateTime? LastResponseAt { get; set; }

    /// <summary>Per question, the answers with an option or a non-blank value.</summary>
    public IReadOnlyList<QuestionCountRow> Answered { get; set; } = [];

    /// <summary>Per question and chosen option (<c>ResponseId</c>), the answers.</summary>
    public IReadOnlyList<OptionCountRow> Responses { get; set; } = [];

    /// <summary>Per value-counted question and trimmed, lower-cased value, the answers.</summary>
    public IReadOnlyList<ValueCountRow> Values { get; set; } = [];

    /// <summary>Per list question and option ID in the list, the answers naming it.</summary>
    public IReadOnlyList<OptionCountRow> ListItems { get; set; } = [];

    /// <summary>Per ranking question and option, its average position (1 = first).</summary>
    public IReadOnlyList<PositionRow> Positions { get; set; } = [];

    /// <summary>Per number question, the statistics of the answers that are numbers.</summary>
    public IReadOnlyList<NumberStatsRow> Numbers { get; set; } = [];

    /// <summary>Per question, up to 5 newest typed answers, newest first, each at most 201 characters.</summary>
    public IReadOnlyList<LatestValueRow> Latest { get; set; } = [];
}

/// <summary>A count per question.</summary>
public sealed class QuestionCountRow
{
    /// <summary>The question.</summary>
    public int QuestionId { get; set; }

    /// <summary>The count.</summary>
    public int Count { get; set; }
}

/// <summary>A count per question and option, with the names the option may have.</summary>
public sealed class OptionCountRow
{
    /// <summary>The question.</summary>
    public int QuestionId { get; set; }

    /// <summary>The option (<c>dbo.Response</c>), or an MIS entity or person ID for an external drop down.</summary>
    public int ResponseId { get; set; }

    /// <summary>The count.</summary>
    public int Count { get; set; }

    /// <summary>The option's name in <c>dbo.Response</c> (deleted options too), when one exists.</summary>
    public string? ResponseName { get; set; }

    /// <summary>The entity's name in <c>dbo.MisEntity</c>, when one exists.</summary>
    public string? EntityName { get; set; }
}

/// <summary>A count per question and value.</summary>
public sealed class ValueCountRow
{
    /// <summary>The question.</summary>
    public int QuestionId { get; set; }

    /// <summary>The value, trimmed and lower-cased.</summary>
    public string Value { get; set; } = string.Empty;

    /// <summary>The count.</summary>
    public int Count { get; set; }
}

/// <summary>An option's average position in a ranking question.</summary>
public sealed class PositionRow
{
    /// <summary>The question.</summary>
    public int QuestionId { get; set; }

    /// <summary>The option.</summary>
    public int ResponseId { get; set; }

    /// <summary>The average position, 1 = first.</summary>
    public decimal AveragePosition { get; set; }

    /// <summary>The answers ranking the option.</summary>
    public int Count { get; set; }

    /// <summary>The option's name in <c>dbo.Response</c>, when one exists.</summary>
    public string? ResponseName { get; set; }
}

/// <summary>A number question's statistics.</summary>
public sealed class NumberStatsRow
{
    /// <summary>The question.</summary>
    public int QuestionId { get; set; }

    /// <summary>The answers that are numbers.</summary>
    public int Count { get; set; }

    /// <summary>Their average.</summary>
    public decimal Average { get; set; }

    /// <summary>The lowest.</summary>
    public decimal Min { get; set; }

    /// <summary>The highest.</summary>
    public decimal Max { get; set; }
}

/// <summary>One of a question's newest typed answers.</summary>
public sealed class LatestValueRow
{
    /// <summary>The question.</summary>
    public int QuestionId { get; set; }

    /// <summary>The answer, at most 201 characters.</summary>
    public string Value { get; set; } = string.Empty;
}
