using GSS.Core.Entities;
using GSS.Core.Interfaces.Base;

namespace GSS.Core.Interfaces;

/// <summary>
/// <see cref="SurveyFieldRule"/> data access.
/// </summary>
public interface ISurveyFieldRuleRepository : IRepository<SurveyFieldRule>
{
    /// <summary>The survey's rules that are not deleted, switched off or not, by name then ID.</summary>
    Task<IReadOnlyList<SurveyFieldRule>> GetBySurveyAsync(int surveyId, CancellationToken cancellationToken = default);

    /// <summary>True if the rule (deleted or not) belongs to the survey.</summary>
    Task<bool> BelongsToSurveyAsync(int surveyFieldRuleId, int surveyId, CancellationToken cancellationToken = default);

    /// <summary>Writes <c>IsActive</c> only; false if the rule is deleted.</summary>
    Task<bool> UpdateActiveAsync(SurveyFieldRule rule, CancellationToken cancellationToken = default);
}
