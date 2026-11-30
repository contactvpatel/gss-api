namespace GSS.Core.Entities;

/// <summary>
/// One saved state of a survey's design (<c>dbo.SurveyDesignVersion</c>), written on each save from the Design step: the
/// theme, the overrides and the thank-you page without its translations. Rows are only added.
/// </summary>
public class SurveyDesignVersion : EntityBase
{
    /// <summary>Identity column.</summary>
    public int SurveyDesignVersionId { get; set; }

    /// <inheritdoc />
    public override int Id
    {
        get => SurveyDesignVersionId;
        set => SurveyDesignVersionId = value;
    }

    /// <summary>The survey.</summary>
    public int SurveyId { get; set; }

    /// <summary>The theme the design was based on; null for the built-in GSS default theme.</summary>
    public int? SurveyThemeId { get; set; }

    /// <summary>The tokens the design set differently from its theme, as a JSON object of token path to value.</summary>
    public string OverridesJson { get; set; } = "{}";

    /// <summary>The thank-you page without translations, as a JSON object.</summary>
    public string ThankYouJson { get; set; } = "{}";
}
