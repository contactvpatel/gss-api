using GSS.Business.Models;
using GSS.Core.Entities;
using GSS.Core.Interfaces;
using GSS.Core.Models;

namespace GSS.Business.Helpers;

/// <summary>
/// The schedule, owner and coverage steps, which only a Karyakar Report survey has.
/// </summary>
internal static class SurveyReport
{
    public const string NotReport = "Only a Karyakar Report survey has this step.";
    public const string Changed = "The survey changed meanwhile. Try again.";

    private const string AssignmentTypeGroup = "SurveyAssignmentTypeId";
    private const string KaryakarReport = "Karyakar Report";

    public static bool IsKaryakar(Survey survey, IReadOnlyList<SurveyCode> codes)
    {
        return codes.Any(c => c.GroupName == AssignmentTypeGroup && c.CodeId == survey.SurveyAssignmentTypeId
            && string.Equals(c.Name, KaryakarReport, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Locks the survey for a write to one of these steps. <c>Survey</c> is null when the write cannot go on: with a
    /// <c>Violation</c> to answer, or with none when there is no such survey.
    /// </summary>
    /// <param name="repository">Survey repository.</param>
    /// <param name="surveyId">The survey.</param>
    /// <param name="departmentId">
    /// The department MIS data was read for before the transaction, or null when the write needs none.
    /// </param>
    /// <param name="cancellationToken">Cancellation token.</param>
    public static async Task<(Survey? Survey, IReadOnlyList<SurveyCode> Codes, RuleViolation? Violation)> LockReportAsync(
        this ISurveyRepository repository, int surveyId, int? departmentId, CancellationToken cancellationToken)
    {
        var survey = await repository.LockAndGetAsync(surveyId, cancellationToken).ConfigureAwait(false);
        if (survey is null)
        {
            return (null, [], null);
        }

        if (departmentId is not null && survey.DepartmentId != departmentId)
        {
            return (null, [], RuleViolation.Conflict(Changed));
        }

        var codes = await repository.GetCodesAsync(cancellationToken).ConfigureAwait(false);
        return IsKaryakar(survey, codes)
            ? (survey, codes, null)
            : (null, codes, RuleViolation.Conflict(NotReport));
    }
}
