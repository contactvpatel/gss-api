using GSS.Core.Entities;
using GSS.Core.Interfaces.Base;
using GSS.Core.Models;

namespace GSS.Core.Interfaces;

/// <summary>
/// <see cref="QuestionResponse"/> data access.
/// </summary>
public interface IQuestionResponseRepository : IRepository<QuestionResponse>
{
    /// <summary>Active links of the question, in display order.</summary>
    Task<IReadOnlyList<QuestionResponse>> GetByQuestionAsync(int questionId, CancellationToken cancellationToken = default);

    /// <summary>Active links of the active questions owned by the departments, by question and display order.</summary>
    Task<IReadOnlyList<QuestionResponse>> GetByDepartmentsAsync(IReadOnlyList<int> departmentIds, CancellationToken cancellationToken = default);

    /// <summary>
    /// The live surveys that hold the question's responses, by survey name then ID: those the question is on now, and
    /// those with collected answers to it.
    /// </summary>
    Task<IReadOnlyList<SurveyUsage>> GetSurveyUsagesAsync(int questionId, CancellationToken cancellationToken = default);
}
