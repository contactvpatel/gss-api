using GSS.Core.Entities;
using GSS.Core.Interfaces.Base;

namespace GSS.Core.Interfaces;

/// <summary>
/// <see cref="SurveyFieldRuleCondition"/> data access.
/// </summary>
public interface ISurveyFieldRuleConditionRepository : IRepository<SurveyFieldRuleCondition>
{
    /// <summary>Active conditions of the rules, by rule then ID.</summary>
    Task<IReadOnlyList<SurveyFieldRuleCondition>> GetByRulesAsync(IReadOnlyList<int> surveyFieldRuleIds, CancellationToken cancellationToken = default);
}
