using GSS.Core.Entities;
using GSS.Core.Interfaces.Base;

namespace GSS.Core.Interfaces;

/// <summary>
/// <see cref="SurveyFieldRuleAction"/> data access.
/// </summary>
public interface ISurveyFieldRuleActionRepository : IRepository<SurveyFieldRuleAction>
{
    /// <summary>Active actions of the rules, by rule then ID.</summary>
    Task<IReadOnlyList<SurveyFieldRuleAction>> GetByRulesAsync(IReadOnlyList<int> surveyFieldRuleIds, CancellationToken cancellationToken = default);
}
