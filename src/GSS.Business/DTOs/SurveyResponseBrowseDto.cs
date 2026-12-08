namespace GSS.Business.DTOs;

/// <summary>One response of a survey in its list of respondents.</summary>
public sealed record SurveyResponseListItemDto
{
    /// <summary>The response.</summary>
    public int SurveyResponseId { get; init; }

    /// <summary>Its place in the order responses arrived, from 1.</summary>
    public int Number { get; init; }

    /// <summary>True when the response is anonymous: no name and no entity are given.</summary>
    public bool Anonymous { get; init; }

    /// <summary>Who filled it in; null when anonymous or not known.</summary>
    public string? Name { get; init; }

    /// <summary>Whom the answers are about, when that is someone else (a family member); else null.</summary>
    public string? SubjectName { get; init; }

    /// <summary>The respondent's entity; null when anonymous or not known.</summary>
    public string? EntityName { get; init; }

    /// <summary>When it was first saved (UTC).</summary>
    public DateTime Created { get; init; }

    /// <summary>When it was last saved (UTC).</summary>
    public DateTime LastUpdated { get; init; }
}

/// <summary>A page of a survey's respondents, in the order responses arrived.</summary>
public sealed record SurveyResponsePageDto
{
    /// <summary>The respondents on this page.</summary>
    public IReadOnlyList<SurveyResponseListItemDto> Items { get; init; } = [];

    /// <summary>The page, from 1.</summary>
    public int Page { get; init; }

    /// <summary>Respondents per page.</summary>
    public int PageSize { get; init; }

    /// <summary>The survey's responses.</summary>
    public int Total { get; init; }

    /// <summary>True when another page follows.</summary>
    public bool HasMore { get; init; }

    /// <summary>True when names could not be looked up; they are then left out.</summary>
    public bool NamesUnavailable { get; init; }
}

/// <summary>One response of a survey: who and when, its place, its neighbours and its answers.</summary>
public sealed record SurveyResponseDetailDto
{
    /// <summary>The response.</summary>
    public int SurveyResponseId { get; init; }

    /// <summary>Its place in the order responses arrived, from 1.</summary>
    public int Number { get; init; }

    /// <summary>The survey's responses.</summary>
    public int Total { get; init; }

    /// <summary>The response before it; null for the first.</summary>
    public int? PreviousId { get; init; }

    /// <summary>The response after it; null for the last.</summary>
    public int? NextId { get; init; }

    /// <summary>True when the response is anonymous: no name and no entity are given.</summary>
    public bool Anonymous { get; init; }

    /// <summary>Who filled it in; null when anonymous or not known.</summary>
    public string? Name { get; init; }

    /// <summary>Whom the answers are about, when that is someone else (a family member); else null.</summary>
    public string? SubjectName { get; init; }

    /// <summary>The respondent's entity; null when anonymous or not known.</summary>
    public string? EntityName { get; init; }

    /// <summary>When it was first saved (UTC).</summary>
    public DateTime Created { get; init; }

    /// <summary>When it was last saved (UTC).</summary>
    public DateTime LastUpdated { get; init; }

    /// <summary>The answers, one per question.</summary>
    public IReadOnlyList<SurveyLaunchAnswerDto> Answers { get; init; } = [];

    /// <summary>For each answered organization or person drop down, by question ID: the chosen value and its name.</summary>
    public IReadOnlyDictionary<int, IReadOnlyList<SurveyExternalOptionDto>> ExternalOptions { get; init; } =
        new Dictionary<int, IReadOnlyList<SurveyExternalOptionDto>>();

    /// <summary>True when names could not be looked up; they are then left out.</summary>
    public bool NamesUnavailable { get; init; }
}
