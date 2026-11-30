using GSS.Business.DTOs;
using GSS.Core.Entities;

namespace GSS.Business.Helpers;

/// <summary>
/// A survey's design history (<c>dbo.SurveyDesignVersion</c>): what each Design step save stored.
/// </summary>
public static class SurveyDesignVersions
{
    /// <summary>Most versions the history lists.</summary>
    public const int ListLimit = 50;

    /// <summary>The thank-you page as a version stores it: without translations.</summary>
    public static string SerializeThankYou(SaveSurveyThankYouDto page)
    {
        ArgumentNullException.ThrowIfNull(page);
        return SurveyThankYou.Serialize(new SurveyThankYouDto
        {
            Heading = page.Heading,
            Message = page.Message,
            Picture = page.Picture,
            ShowClose = page.ShowClose
        });
    }

    /// <summary>A version's thank-you page; the default when it can't be read.</summary>
    public static SaveSurveyThankYouDto ParseThankYou(string? json)
    {
        var page = SurveyThankYou.Parse(json);
        return new SaveSurveyThankYouDto
        {
            Heading = page.Heading,
            Message = page.Message,
            Picture = page.Picture,
            ShowClose = page.ShowClose
        };
    }

    /// <summary>True when the version stores exactly this design.</summary>
    public static bool Matches(SurveyDesignVersion version, int? surveyThemeId, string overridesJson, string thankYouJson)
    {
        ArgumentNullException.ThrowIfNull(version);
        return version.SurveyThemeId == surveyThemeId
            && version.OverridesJson == overridesJson
            && version.ThankYouJson == thankYouJson;
    }
}
