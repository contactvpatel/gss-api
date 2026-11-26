using GSS.Core.Entities;
using GSS.Core.Interfaces.Base;

namespace GSS.Core.Interfaces;

/// <summary>
/// <see cref="SurveyTemplateRegularExpression"/> data access.
/// </summary>
public interface ISurveyTemplateRegularExpressionRepository : IRepository<SurveyTemplateRegularExpression>
{
    /// <summary>Active validations of the survey questions, by survey question then ID.</summary>
    Task<IReadOnlyList<SurveyTemplateRegularExpression>> GetByTemplatesAsync(
        IReadOnlyList<int> surveyTemplateIds, CancellationToken cancellationToken = default);
}
