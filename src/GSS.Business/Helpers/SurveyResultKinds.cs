using GSS.Business.DTOs;
using GSS.Business.Services;
using GSS.Core.Models;

namespace GSS.Business.Helpers;

/// <summary>
/// How a question's answers are summarised, by its type name (the names the code table holds, as the answer form
/// matches them), and which aggregates each kind needs.
/// </summary>
public static class SurveyResultKinds
{
    /// <summary>One option chosen from a list (Drop Down, Multiple Radio Button).</summary>
    public const string Choice = "Choice";

    /// <summary>One option chosen on a scale (Rating Options, Rating Slider).</summary>
    public const string Scale = "Scale";

    /// <summary>Any number of options ticked (Multiple CheckBox).</summary>
    public const string MultiChoice = "MultiChoice";

    /// <summary>One box ticked or not (Single Checkbox).</summary>
    public const string Switch = "Switch";

    /// <summary>A number of stars (Rating Star).</summary>
    public const string Stars = "Stars";

    /// <summary>The options put in order (Ranking).</summary>
    public const string Ranking = "Ranking";

    /// <summary>A typed number (Number, Decimal, Currency).</summary>
    public const string Number = "Number";

    /// <summary>Typed text, a date or a time.</summary>
    public const string Text = "Text";

    /// <summary>Terms agreed to (Consent).</summary>
    public const string Consent = "Consent";

    /// <summary>A drawn signature.</summary>
    public const string Signature = "Signature";

    /// <summary>An organization or person chosen from MIS.</summary>
    public const string External = "External";

    /// <summary>Any other type: only the answered count.</summary>
    public const string Other = "Other";

    private static readonly Dictionary<string, string> Kinds = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Drop Down"] = Choice,
        ["Multiple Radio Button"] = Choice,
        ["Rating Options"] = Scale,
        ["Rating Slider"] = Scale,
        ["Multiple CheckBox"] = MultiChoice,
        ["Single Checkbox"] = Switch,
        [QuestionTypeNames.RatingStar] = Stars,
        [QuestionTypeNames.Ranking] = Ranking,
        [QuestionTypeNames.Number] = Number,
        [QuestionTypeNames.Decimal] = Number,
        [QuestionTypeNames.Currency] = Number,
        ["Text Box"] = Text,
        ["Text Area (Multiline Text Box)"] = Text,
        [QuestionTypeNames.Email] = Text,
        [QuestionTypeNames.Phone] = Text,
        ["Date"] = Text,
        ["Time"] = Text,
        [QuestionTypeNames.DateTime] = Text,
        [QuestionTypeNames.Consent] = Consent,
        [QuestionTypeNames.Signature] = Signature,
        [SurveyExternalOptionsService.RegionDropDown] = External,
        [SurveyExternalOptionsService.CenterDropDown] = External,
        [SurveyExternalOptionsService.ZoneDropDown] = External,
        [SurveyExternalOptionsService.KathaSevakDropDown] = External,
        [SurveyExternalOptionsService.PujyaSaintDropDown] = External
    };

    /// <summary>The kind of a question type; <see cref="Other"/> for a type without one.</summary>
    public static string For(string questionTypeName)
    {
        return Kinds.GetValueOrDefault(questionTypeName?.Trim() ?? string.Empty, Other);
    }

    /// <summary>The aggregates the survey's questions need, by kind.</summary>
    public static SurveyResultsQuery Query(int surveyId, IEnumerable<SurveyQuestionDto> questions)
    {
        ArgumentNullException.ThrowIfNull(questions);
        var byKind = questions.Select(q => (q.QuestionId, Kind: For(q.QuestionTypeName))).ToList();

        List<int> Ids(params string[] kinds)
        {
            return [.. byKind.Where(q => kinds.Contains(q.Kind)).Select(q => q.QuestionId).Distinct()];
        }

        return new SurveyResultsQuery(
            surveyId,
            Ids(Switch, Stars, Scale),
            Ids(MultiChoice),
            Ids(Ranking),
            Ids(Number),
            Ids(Number, Text));
    }
}
