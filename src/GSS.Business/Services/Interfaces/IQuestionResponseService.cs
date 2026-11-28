using GSS.Business.DTOs;
using GSS.Business.Models;

namespace GSS.Business.Services.Interfaces;

/// <summary>
/// The answer options of questions: which responses a question offers, and in what order.
/// </summary>
public interface IQuestionResponseService
{
    /// <summary>Gets the questions of the departments that have responses, by question ID.</summary>
    Task<IReadOnlyList<QuestionResponseDto>> GetByDepartmentsAsync(IReadOnlyList<int> departmentIds, CancellationToken cancellationToken = default);

    /// <summary>Gets the responses of one question; NotFound when it has none.</summary>
    Task<Result<QuestionResponseDto>> GetByQuestionAsync(int questionId, CancellationToken cancellationToken = default);

    /// <summary>Assigns responses to a question that has none (Conflict otherwise).</summary>
    Task<Result<QuestionResponseDto>> CreateAsync(CreateQuestionResponseDto createDto, CancellationToken cancellationToken = default);

    /// <summary>Replaces the responses of a question that has some (NotFound otherwise).</summary>
    Task<Result<QuestionResponseDto>> UpdateAsync(int questionId, UpdateQuestionResponseDto updateDto, CancellationToken cancellationToken = default);

    /// <summary>
    /// The surveys that hold the question's responses: those of the departments by name, the rest only counted.
    /// </summary>
    Task<UsingSurveysDto> GetSurveysAsync(int questionId, IReadOnlyList<int> departmentIds, CancellationToken cancellationToken = default);

    /// <summary>Unassigns every response of a question; success also when it had none.</summary>
    Task<Result<int>> DeleteAsync(int questionId, CancellationToken cancellationToken = default);
}
