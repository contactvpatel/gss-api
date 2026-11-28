using GSS.Business.DTOs;
using GSS.Core.Models;

namespace GSS.Business.Helpers;

/// <summary>What a caller may be told about the surveys that use a record.</summary>
internal static class SurveyUsages
{
    /// <summary>
    /// True when a move would leave a survey that uses the record in another department than the record. A move that
    /// brings the record to its surveys' department is allowed. Nothing is read without a move; one query otherwise.
    /// </summary>
    public static async Task<bool> WouldLeaveBehindAsync(
        IReadOnlyList<(int UsedId, int DepartmentId)> moves,
        Func<IReadOnlyList<int>, CancellationToken, Task<IReadOnlyList<SurveyUsage>>> getUsages,
        CancellationToken cancellationToken)
    {
        if (moves.Count == 0)
        {
            return false;
        }

        var usages = await getUsages([.. moves.Select(m => m.UsedId)], cancellationToken).ConfigureAwait(false);
        return moves.Any(m => usages.Any(u => u.UsedId == m.UsedId && u.DepartmentId != m.DepartmentId));
    }

    /// <summary>The surveys of the departments by name; those of other departments are only counted.</summary>
    public static UsingSurveysDto ForCaller(IReadOnlyList<SurveyUsage> usages, IReadOnlyList<int> departmentIds)
    {
        var named = usages.Where(u => departmentIds.Contains(u.DepartmentId)).ToList();
        return new UsingSurveysDto
        {
            Surveys = [.. named.Select(u => new UsingSurveyDto { SurveyId = u.SurveyId, Name = u.SurveyName, IsActive = u.IsActive })],
            OtherSurveyCount = usages.Count - named.Count
        };
    }
}
