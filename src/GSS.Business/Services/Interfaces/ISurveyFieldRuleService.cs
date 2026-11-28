using GSS.Business.DTOs;
using GSS.Business.Models;

namespace GSS.Business.Services.Interfaces;

/// <summary>
/// The field rules of a survey. A missing survey, or a rule of another survey, is <c>NotFound</c>.
/// </summary>
public interface ISurveyFieldRuleService
{
    /// <summary>The survey's rules by name, with their conditions and actions.</summary>
    Task<Result<IReadOnlyList<SurveyFieldRuleDto>>> GetAsync(int surveyId, CancellationToken cancellationToken = default);

    /// <summary>Creates a rule.</summary>
    Task<Result<SurveyFieldRuleDto>> CreateAsync(int surveyId, SaveSurveyFieldRuleDto dto, CancellationToken cancellationToken = default);

    /// <summary>Replaces a rule, keeping the rows sent unchanged.</summary>
    Task<Result<int>> UpdateAsync(
        int surveyId, int surveyFieldRuleId, SaveSurveyFieldRuleDto dto, CancellationToken cancellationToken = default);

    /// <summary>Switches a rule on or off without changing it; one already in that state succeeds.</summary>
    Task<Result<int>> SetActiveAsync(int surveyId, int surveyFieldRuleId, bool active, CancellationToken cancellationToken = default);

    /// <summary>Deletes a rule with its conditions and actions; one already deleted succeeds.</summary>
    Task<Result<int>> DeleteAsync(int surveyId, int surveyFieldRuleId, CancellationToken cancellationToken = default);
}
