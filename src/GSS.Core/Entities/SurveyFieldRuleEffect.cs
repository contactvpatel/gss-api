namespace GSS.Core.Entities;

/// <summary>
/// What a field rule does to a question besides showing or hiding it (<c>dbo.SurveyFieldRuleEffect</c>): make it
/// required, enable or disable it, or set its answer. The legacy app never reads it.
/// </summary>
public class SurveyFieldRuleEffect : EntityBase
{
    /// <summary>Identity column.</summary>
    public int SurveyFieldRuleEffectId { get; set; }

    /// <inheritdoc />
    public override int Id
    {
        get => SurveyFieldRuleEffectId;
        set => SurveyFieldRuleEffectId = value;
    }

    /// <summary>The rule.</summary>
    public int SurveyFieldRuleId { get; set; }

    /// <summary><c>Require</c>, <c>Enable</c>, <c>Disable</c> or <c>SetValue</c>.</summary>
    public string EffectType { get; set; } = string.Empty;

    /// <summary>The question the rule acts on.</summary>
    public int QuestionId { get; set; }

    /// <summary>The option a <c>SetValue</c> chooses; null for a typed value and the other effects.</summary>
    public int? ResponseId { get; set; }

    /// <summary>The typed value a <c>SetValue</c> enters; null for an option and the other effects.</summary>
    public string? Value { get; set; }
}
