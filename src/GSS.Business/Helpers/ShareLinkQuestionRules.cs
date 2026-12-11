using GSS.Business.DTOs;
using GSS.Business.Services;
using GSS.Core.Entities;

namespace GSS.Business.Helpers;

/// <summary>
/// Which of a survey's questions a share link cannot serve. A link carries no position, so the drop-downs filled from
/// the respondent's MIS position would be empty; a public link would also publish the Pujya Saint list to anyone.
/// </summary>
public static class ShareLinkQuestionRules
{
    /// <summary>The names of the questions that block a link of <paramref name="accessMode"/>, in the given order.</summary>
    public static string[] Check(IEnumerable<SurveyQuestionDto> questions, string accessMode)
    {
        ArgumentNullException.ThrowIfNull(questions);
        bool isPublic = string.Equals(accessMode, ShareLinkAccessModes.Public, StringComparison.Ordinal);
        return [.. questions.Where(q => Blocks(q.QuestionTypeName, isPublic)).Select(q => q.Name)];
    }

    private static bool Blocks(string typeName, bool isPublic)
    {
        return typeName is SurveyExternalOptionsService.RegionDropDown
                or SurveyExternalOptionsService.CenterDropDown
                or SurveyExternalOptionsService.ZoneDropDown
                or SurveyExternalOptionsService.KathaSevakDropDown
            || (isPublic && typeName == SurveyExternalOptionsService.PujyaSaintDropDown);
    }
}
