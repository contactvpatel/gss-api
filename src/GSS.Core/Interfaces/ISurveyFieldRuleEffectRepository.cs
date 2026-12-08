using GSS.Core.Entities;
using GSS.Core.Interfaces.Base;

namespace GSS.Core.Interfaces;

/// <summary>
/// <see cref="SurveyFieldRuleEffect"/> data access.
/// </summary>
public interface ISurveyFieldRuleEffectRepository : IRepository<SurveyFieldRuleEffect>
{
    /// <summary>Active effects of the rules, by rule then ID.</summary>
    Task<IReadOnlyList<SurveyFieldRuleEffect>> GetByRulesAsync(IReadOnlyList<int> surveyFieldRuleIds, CancellationToken cancellationToken = default);
}
