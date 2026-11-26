namespace GSS.Business.DTOs;

/// <summary>What adding a coverage selection did.</summary>
public sealed record SurveyCoverageAddedDto
{
    /// <summary>Rows added.</summary>
    public int Added { get; init; }

    /// <summary>Rows the survey already had.</summary>
    public int Skipped { get; init; }
}
