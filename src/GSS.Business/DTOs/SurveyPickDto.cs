namespace GSS.Business.DTOs;

/// <summary>Something that can be picked.</summary>
public sealed record SurveyPickDto
{
    /// <summary>MIS ID.</summary>
    public int Id { get; init; }

    /// <summary>Name.</summary>
    public required string Name { get; init; }
}
