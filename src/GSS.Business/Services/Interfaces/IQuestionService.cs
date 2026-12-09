using GSS.Business.DTOs;
using GSS.Business.Models;

namespace GSS.Business.Services.Interfaces;

/// <summary>
/// Question operations. A question is owned by one department.
/// </summary>
public interface IQuestionService : IEntityService<QuestionDto, CreateQuestionDto, UpdateQuestionDto>
{
    /// <summary>Gets the questions owned by the departments, ordered by name.</summary>
    Task<IReadOnlyList<QuestionDto>> GetByDepartmentsAsync(IReadOnlyList<int> departmentIds, CancellationToken cancellationToken = default);

    /// <summary>True if the active question is owned by one of the departments.</summary>
    Task<bool> IsInDepartmentsAsync(int questionId, IReadOnlyList<int> departmentIds, CancellationToken cancellationToken = default);

    /// <summary>
    /// The surveys that use the question: those of the departments by name, the rest only counted.
    /// </summary>
    Task<UsingSurveysDto> GetSurveysAsync(int questionId, IReadOnlyList<int> departmentIds, CancellationToken cancellationToken = default);

    /// <summary>Gets the question types for the type picker.</summary>
    Task<IReadOnlyList<QuestionTypeDto>> GetQuestionTypesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Updates a question and, when its type or department changes, its responses to fit, all in one transaction. Callers
    /// use this, not the inherited <c>UpdateAsync</c>, which writes the question alone.
    /// </summary>
    Task<Result<QuestionDto>> UpdateWithOptionsAsync(int questionId, UpdateQuestionDto updateDto, CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates a question. A single-checkbox question also gets its fixed "Checked" and "Unchecked" options, all in one
    /// transaction. Callers use this, not the inherited <c>CreateAsync</c>, which writes the question alone.
    /// </summary>
    Task<Result<QuestionDto>> CreateWithOptionsAsync(CreateQuestionDto createDto, CancellationToken cancellationToken = default);
}
