namespace GSS.Core.Entities;

/// <summary>
/// A category of surveys (<c>dbo.Section</c>), owned by one department.
/// </summary>
public class Section : EntityBase
{
    /// <summary>Identity column.</summary>
    public int SectionId { get; set; }

    /// <inheritdoc />
    public override int Id
    {
        get => SectionId;
        set => SectionId = value;
    }

    /// <summary>Name, unique among the active sections of one department.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Description.</summary>
    public string? Description { get; set; }

    /// <summary>Owning department (an MIS department ID).</summary>
    public int DepartmentId { get; set; }

    /// <summary>Translations as the legacy JSON <c>{"gu":{"Name":"...","Description":"..."}}</c>; null or <c>{}</c> when there are none.</summary>
    public string? LanguageMetadata { get; set; }
}
