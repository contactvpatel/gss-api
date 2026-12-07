namespace GSS.Core.Entities;

/// <summary>
/// A survey question (<c>dbo.Question</c>), owned by one department.
/// </summary>
public class Question : EntityBase
{
    /// <summary>Identity column.</summary>
    public int QuestionId { get; set; }

    /// <inheritdoc />
    public override int Id
    {
        get => QuestionId;
        set => QuestionId = value;
    }

    /// <summary>Question text, unique among the active questions of one department and question type.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Question type: a <c>dbo.Code</c> ID of the <c>QuestionTypeId</c> code group.</summary>
    public int QuestionTypeId { get; set; }

    /// <summary>Owning department (an MIS department ID).</summary>
    public int DepartmentId { get; set; }

    /// <summary>Translations as JSON, e.g. <c>{"gu":{"Name":"..."}}</c> (legacy format); null when none.</summary>
    public string? LanguageMetadata { get; set; }

    /// <summary>Options of the question's type as JSON, e.g. <c>{"currencyCode":"INR"}</c>; null when none.</summary>
    public string? Settings { get; set; }
}
