namespace GSS.Business.Helpers;

/// <summary>
/// What a field rule's effect does to a question (<c>SurveyFieldRuleEffect.EffectType</c>). Like branches, these are not
/// <c>dbo.Code</c> rows, so the legacy app's rule form never offers them.
/// </summary>
public static class SurveyRuleEffectTypes
{
    /// <summary>The question needs an answer while the rule matches (on top of its own required setting).</summary>
    public const string Require = "Require";

    /// <summary>The question cannot be answered until the rule matches.</summary>
    public const string Enable = "Enable";

    /// <summary>The question cannot be answered while the rule matches; its answer stays.</summary>
    public const string Disable = "Disable";

    /// <summary>When the rule comes to match, the question's answer is set: one of its options, or a typed value.</summary>
    public const string SetValue = "SetValue";

    /// <summary>Every type.</summary>
    public static readonly IReadOnlyList<string> All = [Require, Enable, Disable, SetValue];

    /// <summary>The question types whose answer a rule sets by choosing one of their options.</summary>
    public static readonly IReadOnlyList<string> OptionTypes =
        ["Drop Down", "Multiple Radio Button", "Rating Options", "Multiple CheckBox", "Single Checkbox"];

    /// <summary>The question types whose answer a rule sets by entering a value.</summary>
    public static readonly IReadOnlyList<string> TypedTypes =
    [
        "Text Box", "Text Area (Multiline Text Box)", QuestionTypeNames.Number, QuestionTypeNames.Decimal,
        QuestionTypeNames.Currency, QuestionTypeNames.Email, QuestionTypeNames.Phone
    ];
}
