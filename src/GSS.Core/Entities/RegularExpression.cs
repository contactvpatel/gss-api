namespace GSS.Core.Entities;

/// <summary>
/// A reusable validation pattern (<c>dbo.RegularExpression</c>) that survey questions can apply to answers.
/// Not owned by a department.
/// </summary>
public class RegularExpression : EntityBase
{
    /// <summary>Identity column.</summary>
    public int RegularExpressionId { get; set; }

    /// <inheritdoc />
    public override int Id
    {
        get => RegularExpressionId;
        set => RegularExpressionId = value;
    }

    /// <summary>Name, unique among the active regular expressions.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Description.</summary>
    public string? Description { get; set; }

    /// <summary>The .NET/JavaScript-compatible pattern.</summary>
    public string Pattern { get; set; } = string.Empty;

    /// <summary>Message shown when an answer does not match.</summary>
    public string ValidationMessage { get; set; } = string.Empty;

    /// <summary>Translations as the legacy JSON <c>{"gu":{"ValidationMessage":"..."}}</c>; null or <c>{}</c> when there are none.</summary>
    public string? LanguageMetadata { get; set; }
}
