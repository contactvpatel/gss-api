namespace GSS.Core.Entities;

/// <summary>
/// How one survey looks (<c>dbo.SurveyDesign</c>): the theme it is based on, the tokens it overrides, and its thank-you
/// page. A survey has at most one active row; one without a row uses the built-in GSS default theme.
/// </summary>
public class SurveyDesign : EntityBase
{
    /// <summary>Identity column.</summary>
    public int SurveyDesignId { get; set; }

    /// <inheritdoc />
    public override int Id
    {
        get => SurveyDesignId;
        set => SurveyDesignId = value;
    }

    /// <summary>The survey.</summary>
    public int SurveyId { get; set; }

    /// <summary>The theme the design is based on; null for the built-in GSS default theme.</summary>
    public int? SurveyThemeId { get; set; }

    /// <summary>The tokens the survey sets differently from its theme, as a JSON object of token path to value.</summary>
    public string OverridesJson { get; set; } = "{}";

    /// <summary>The thank-you page, as a JSON object.</summary>
    public string ThankYouJson { get; set; } = "{}";
}
