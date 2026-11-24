namespace GSS.Core.Entities;

/// <summary>
/// An answer option text (<c>dbo.Response</c>), owned by one department and reusable across questions.
/// </summary>
public class Response : EntityBase
{
    /// <summary>Identity column.</summary>
    public int ResponseId { get; set; }

    /// <inheritdoc />
    public override int Id
    {
        get => ResponseId;
        set => ResponseId = value;
    }

    /// <summary>Option text, unique among the active responses of one department.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Owning department (an MIS department ID).</summary>
    public int DepartmentId { get; set; }

    /// <summary>Translations as JSON, e.g. <c>{"gu":{"Name":"..."}}</c> (legacy format); null when none.</summary>
    public string? LanguageMetadata { get; set; }
}
