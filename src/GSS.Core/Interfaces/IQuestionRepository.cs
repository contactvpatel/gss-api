using GSS.Core.Entities;
using GSS.Core.Interfaces.Base;
using GSS.Core.Models;

namespace GSS.Core.Interfaces;

/// <summary>
/// <see cref="Question"/> data access.
/// </summary>
public interface IQuestionRepository : IRepository<Question>
{
    /// <summary>Active questions owned by the departments, ordered by name then ID.</summary>
    Task<IReadOnlyList<Question>> GetByDepartmentsAsync(IReadOnlyList<int> departmentIds, CancellationToken cancellationToken = default);

    /// <summary>True if another active question of the department and type has the text (<paramref name="excludeId"/>: the one being edited, 0 for a new one).</summary>
    Task<bool> ExistsAsync(string name, int departmentId, int questionTypeId, int excludeId, CancellationToken cancellationToken = default);

    /// <summary>
    /// The given question IDs with at least one active survey template of a non-deleted survey. A deleted survey leaves
    /// its rows active, so they are not counted.
    /// </summary>
    Task<IReadOnlyList<int>> FindIdsWithActiveSurveyTemplatesAsync(IReadOnlyList<int> questionIds, CancellationToken cancellationToken = default);

    /// <summary>
    /// The live surveys that use the given questions, by survey name then ID: those a question is on now, and those with
    /// collected answers to it.
    /// </summary>
    Task<IReadOnlyList<SurveyUsage>> GetSurveyUsagesAsync(IReadOnlyList<int> questionIds, CancellationToken cancellationToken = default);

    /// <summary>
    /// Takes an update lock on the active question's row, held until the current transaction ends, so writers of one
    /// question's responses run one after the other. False when there is no active question with the ID.
    /// </summary>
    Task<bool> LockAsync(int questionId, CancellationToken cancellationToken = default);

    /// <summary>True if the active question belongs to one of the departments.</summary>
    Task<bool> IsInDepartmentsAsync(int questionId, IReadOnlyList<int> departmentIds, CancellationToken cancellationToken = default);

    /// <summary>The active question types (the <c>QuestionTypeId</c> code group), by display order then name.</summary>
    Task<IReadOnlyList<QuestionType>> GetQuestionTypesAsync(CancellationToken cancellationToken = default);
}
