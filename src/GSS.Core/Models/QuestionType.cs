namespace GSS.Core.Models;

/// <summary>A question type: a <c>dbo.Code</c> row of the <c>QuestionTypeId</c> code group.</summary>
public sealed class QuestionType
{
    /// <summary>Code ID, stored as <c>Question.QuestionTypeId</c>.</summary>
    public int CodeId { get; init; }

    /// <summary>Display name, e.g. <c>Text Box</c>.</summary>
    public string Name { get; init; } = string.Empty;
}
