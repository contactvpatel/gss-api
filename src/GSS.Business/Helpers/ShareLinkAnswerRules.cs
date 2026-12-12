using GSS.Business.DTOs;
using GSS.Business.Services;

namespace GSS.Business.Helpers;

/// <summary>
/// What a response saved through a share link must satisfy beyond the legacy launch checks. The legacy page checked
/// required answers only in the browser, which is acceptable behind a host's own sign-in; a share link is open to the
/// public (or to every signed-in person), and each saved response takes one of the link's response slots, so an empty
/// or option-forged submission is refused here. Other launches keep the legacy behaviour.
/// </summary>
public static class ShareLinkAnswerRules
{
    /// <summary>The 400 message of a submission with no answer at all.</summary>
    public const string NoAnswerMessage = "Answer at least one question before submitting.";

    /// <summary>Question types whose answer lives in the value only; an option ID cannot be stored for them.</summary>
    private static readonly HashSet<string> ValueOnlyTypes =
    [
        "Text Box", "Text Area (Multiline Text Box)", "Date", "Time", "Multiple CheckBox", QuestionTypeNames.Ranking
    ];

    /// <summary>
    /// Why the answers cannot be saved through a share link, or null when they can: no option ID on a question that
    /// stores none, at least one non-empty answer, and every required question answered. Questions a field rule
    /// shows, hides, requires or enables are not held to <c>IsMandatory</c> (the rule decides in the browser, and the
    /// server does not evaluate rules), and a survey with a branch (skip, end) is not checked for required answers at
    /// all, since the respondent may never have reached a question.
    /// </summary>
    public static string? Check(SurveyRenderDto survey, IReadOnlyList<SurveyLaunchAnswerDto> answers)
    {
        ArgumentNullException.ThrowIfNull(survey);
        ArgumentNullException.ThrowIfNull(answers);
        var byId = survey.Questions.GroupBy(q => q.QuestionId).ToDictionary(g => g.Key, g => g.First());
        foreach (var answer in answers)
        {
            if (answer.ResponseId is { } responseId && byId.TryGetValue(answer.QuestionId, out var question)
                && !MayCarryResponseId(question, responseId))
            {
                return $"Question {answer.QuestionId} takes no option.";
            }
        }

        var answered = answers
            .Where(a => IsAnswered(a, byId.GetValueOrDefault(a.QuestionId)))
            .Select(a => a.QuestionId).ToHashSet();
        if (answered.Count == 0)
        {
            return NoAnswerMessage;
        }

        var activeRules = survey.FieldRules.Where(r => r.IsActive).ToList();
        if (activeRules.Any(r => r.Branches.Count > 0))
        {
            return null;
        }

        var ruled = activeRules
            .SelectMany(r => r.Actions.Select(a => a.QuestionId).Concat(r.Effects.Select(e => e.QuestionId)))
            .ToHashSet();
        string[] missing = [.. survey.Questions
            .Where(q => q.IsMandatory && !ruled.Contains(q.QuestionId) && !answered.Contains(q.QuestionId))
            .Select(q => q.Name)];
        return missing.Length == 0
            ? null
            : $"These required questions are not answered: {string.Join(", ", missing)}.";
    }

    /// <summary>
    /// Whether the answer says anything. The page never sends null for a rating or a check box: an unrated Rating Star
    /// is <c>"0"</c> and an unticked Single Checkbox <c>"false"</c>, and neither counts (a required check box needs
    /// <c>true</c>).
    /// </summary>
    private static bool IsAnswered(SurveyLaunchAnswerDto answer, SurveyQuestionDto? question)
    {
        if (answer.ResponseId is not null)
        {
            return true;
        }

        string value = answer.Value?.Trim() ?? string.Empty;
        return question?.QuestionTypeName switch
        {
            "Rating Star" => int.TryParse(value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int stars) && stars >= 1,
            "Single Checkbox" => value.Length > 0 && !value.Equals("false", StringComparison.OrdinalIgnoreCase),
            _ => value.Length > 0
        };
    }

    /// <summary>
    /// Whether an answer to the question may name <paramref name="responseId"/>. Typed and external answers carry
    /// none; a single check box names one of its options and a rating its symbol number. Every other type is checked
    /// against its options by the legacy rules.
    /// </summary>
    private static bool MayCarryResponseId(SurveyQuestionDto question, int responseId)
    {
        string type = question.QuestionTypeName;
        if (SurveyExternalOptionsService.IsExternal(type) || ValueOnlyTypes.Contains(type))
        {
            return false;
        }

        return type switch
        {
            "Single Checkbox" => question.Responses.Any(r => r.ResponseId == responseId),
            "Rating Star" => responseId >= 1 && responseId <= QuestionSettings.RatingCount(question.Settings),
            _ => true
        };
    }
}
