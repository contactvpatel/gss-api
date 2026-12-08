using GSS.Core.Models;

namespace GSS.Business.Helpers;

/// <summary>
/// Who a stored response names, and when it must name no one. <c>CreatedBy</c> is the user who filled it in (0 when the
/// link named none); <c>PersonId</c> the person it is about (ERS only, null for EMS rows and anonymous answers). A
/// response without a filler is credited to the person it is about. A response is anonymous on an anonymous survey, and
/// on an optional one when it stores no person: such a row may be an anonymous choice, and is never named.
/// </summary>
public static class SurveyRespondents
{
    /// <summary>True when the response must name no one.</summary>
    public static bool IsAnonymous(string anonymity, int? personId)
    {
        return anonymity == SurveyAnonymity.Yes || (anonymity == SurveyAnonymity.Optional && personId is null);
    }

    /// <summary>
    /// The person named as having answered: <c>CreatedBy</c>, or the person the response is about when the link named
    /// no filler; 0 when neither is known.
    /// </summary>
    public static int RespondentId(SurveyResponseRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return row.CreatedBy > 0 ? row.CreatedBy : row.PersonId is > 0 and var person ? person : 0;
    }

    /// <summary>The person the response is about when that is not the respondent ("for whom"); null otherwise.</summary>
    public static int? SubjectId(SurveyResponseRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return row.PersonId is > 0 and var subject && subject != RespondentId(row) ? subject : null;
    }

    /// <summary>The MIS person IDs to name for the rows: respondents and subjects of the named rows, distinct, never 0.</summary>
    public static IReadOnlyList<int> PersonIdsToName(IEnumerable<SurveyResponseRow> rows, string anonymity)
    {
        ArgumentNullException.ThrowIfNull(rows);
        return
        [
            .. rows
                .Where(r => !IsAnonymous(anonymity, r.PersonId))
                .SelectMany(r => new[] { RespondentId(r), SubjectId(r) ?? 0 })
                .Where(id => id > 0)
                .Distinct()
        ];
    }

    /// <summary>"First Middle Last" with blank parts left out; null when every part is blank.</summary>
    public static string? FullName(MisPersonModel person)
    {
        ArgumentNullException.ThrowIfNull(person);
        string name = string.Join(' ', new[] { person.FirstName, person.MiddleName, person.LastName }
            .Select(part => part?.Trim())
            .Where(part => !string.IsNullOrEmpty(part)));
        return name.Length == 0 ? null : name;
    }
}
