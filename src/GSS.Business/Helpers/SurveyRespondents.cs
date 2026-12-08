using GSS.Core.Models;

namespace GSS.Business.Helpers;

/// <summary>
/// Who a stored response names, and when it must name no one. <c>CreatedBy</c> is the user who filled it in;
/// <c>PersonId</c> the person it is about (ERS only, null for EMS rows and anonymous answers). A response is anonymous on
/// an anonymous survey, and on an optional one when it stores no person: such a row may be an anonymous choice, and is
/// never named.
/// </summary>
public static class SurveyRespondents
{
    /// <summary>True when the response must name no one.</summary>
    public static bool IsAnonymous(string anonymity, int? personId)
    {
        return anonymity == SurveyAnonymity.Yes || (anonymity == SurveyAnonymity.Optional && personId is null);
    }

    /// <summary>The MIS person IDs to name for the rows: respondents and subjects of the named rows, distinct, never 0.</summary>
    public static IReadOnlyList<int> PersonIdsToName(IEnumerable<SurveyResponseRow> rows, string anonymity)
    {
        ArgumentNullException.ThrowIfNull(rows);
        return
        [
            .. rows
                .Where(r => !IsAnonymous(anonymity, r.PersonId))
                .SelectMany(r => new[] { r.CreatedBy, r.PersonId ?? 0 })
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
