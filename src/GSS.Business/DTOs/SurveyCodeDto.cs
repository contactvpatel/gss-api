namespace GSS.Business.DTOs;

/// <summary>
/// One value of a survey picker.
/// </summary>
public sealed record SurveyCodeDto
{
    /// <summary>Code ID to send back.</summary>
    public int CodeId { get; init; }

    /// <summary>Display name.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>Position in the picker.</summary>
    public int DisplayOrder { get; init; }
}
