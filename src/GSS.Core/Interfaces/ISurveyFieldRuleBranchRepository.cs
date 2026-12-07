using GSS.Core.Entities;
using GSS.Core.Interfaces.Base;

namespace GSS.Core.Interfaces;

/// <summary>
/// <see cref="SurveyFieldRuleBranch"/> data access.
/// </summary>
public interface ISurveyFieldRuleBranchRepository : IRepository<SurveyFieldRuleBranch>
{
    /// <summary>Active branches of the rules, by rule then ID.</summary>
    Task<IReadOnlyList<SurveyFieldRuleBranch>> GetByRulesAsync(IReadOnlyList<int> surveyFieldRuleIds, CancellationToken cancellationToken = default);
}
