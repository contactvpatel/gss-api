namespace GSS.Api.Models;

/// <summary>A page of a survey's respondents.</summary>
public class SurveyResponsesQuery
{
    /// <summary>Respondents per page when pageSize is omitted.</summary>
    public const int DefaultPageSize = 50;

    /// <summary>The most respondents per page.</summary>
    public const int MaxPageSize = 100;

    /// <summary>Page number, from 1 (default 1).</summary>
    public int Page { get; set; } = 1;

    /// <summary>Respondents per page (1-100, default 50).</summary>
    public int PageSize { get; set; } = DefaultPageSize;
}
