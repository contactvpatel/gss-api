using GSS.Business.DTOs;
using GSS.Core.Models;

namespace GSS.Business.Helpers;

/// <summary>What a caller may be told about the surveys that use a record.</summary>
internal static class SurveyUsages
{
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
