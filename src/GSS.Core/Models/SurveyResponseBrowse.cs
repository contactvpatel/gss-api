namespace GSS.Core.Models;

/// <summary>
/// One response of a survey as the response browser reads it. Holds the IDs of the people it names, which the server
/// uses to look up names and never returns.
/// </summary>
public sealed class SurveyResponseRow
{
    /// <summary>The response.</summary>
    public int SurveyResponseId { get; set; }

    /// <summary>The user who filled it in (the link's <c>uid</c>, a MIS person ID); 0 when the link had none.</summary>
    public int CreatedBy { get; set; }

    /// <summary>The person the answers are about (ERS's <c>prid</c>); null for EMS rows and anonymous answers.</summary>
    public int? PersonId { get; set; }

    /// <summary>The name of its entity (<c>EntityId</c>, else <c>PersonEntityId</c>) in <c>dbo.MisEntity</c>.</summary>
    public string? EntityName { get; set; }

    /// <summary>First save, as stored (legacy <c>datetime</c>, UTC).</summary>
    public DateTime Created { get; set; }

    /// <summary>Last save, as stored (legacy <c>datetime</c>, UTC).</summary>
    public DateTime LastUpdated { get; set; }
}

/// <summary>One page of a survey's active responses in arrival order, and how many there are.</summary>
public sealed class SurveyResponsePageRows
{
    /// <summary>The page.</summary>
    public IReadOnlyList<SurveyResponseRow> Rows { get; set; } = [];

    /// <summary>The survey's active responses.</summary>
    public int Total { get; set; }
}

/// <summary>One active response, its place in arrival order and its neighbours.</summary>
public sealed class SurveyResponsePlace
{
    /// <summary>The response.</summary>
    public SurveyResponseRow Row { get; set; } = new();

    /// <summary>Its place in arrival order, from 1.</summary>
    public int Number { get; set; }

    /// <summary>The survey's active responses.</summary>
    public int Total { get; set; }

    /// <summary>The active response before it; null for the first.</summary>
    public int? PreviousId { get; set; }

    /// <summary>The active response after it; null for the last.</summary>
    public int? NextId { get; set; }
}
