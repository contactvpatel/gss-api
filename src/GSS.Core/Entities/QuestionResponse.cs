namespace GSS.Core.Entities;

/// <summary>
/// Links a question to one of its answer options (<c>dbo.QuestionResponse</c>).
/// </summary>
public class QuestionResponse : EntityBase
{
    /// <summary>Identity column.</summary>
    public int QuestionResponseId { get; set; }

    /// <inheritdoc />
    public override int Id
    {
        get => QuestionResponseId;
        set => QuestionResponseId = value;
    }

    /// <summary>The question.</summary>
    public int QuestionId { get; set; }

    /// <summary>The answer option.</summary>
    public int ResponseId { get; set; }

    /// <summary>Position of the option among the question's options.</summary>
    public int DisplayOrder { get; set; }
}
