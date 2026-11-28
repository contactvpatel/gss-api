using Asp.Versioning;
using GSS.Api.Authorization;
using GSS.Api.Filters;
using GSS.Api.Models;
using GSS.Business.DTOs;
using GSS.Business.Services.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace GSS.Api.Controllers;

/// <summary>
/// Manages the answer options of questions: which responses a question offers and in what order. Options are keyed by
/// question. Callers see and change only the questions of their own and granted departments; another department's
/// question is answered like a missing one (404), so IDs cannot be probed.
/// </summary>
[ApiController]
[ApiVersion("1")]
[Route("api/v{version:apiVersion}/question-responses")]
[Produces("application/json")]
public class QuestionResponseController(
    IQuestionResponseService questionResponseService,
    IQuestionService questionService,
    IDepartmentAccessScopeProvider scopeProvider) : ApiControllerBase
{
    private const string EntityName = "Question";

    /// <summary>
    /// Lists the questions of the caller's own and granted departments that have responses.
    /// </summary>
    /// <returns>One entry per question with its response IDs in display order; an empty list when there are none.</returns>
    [HttpGet]
    [ClientCache]
    [AsmAuthorize(ModuleCode.QuestionsResponses, AccessType.View)]
    [ProducesResponseType(typeof(Response<IReadOnlyList<QuestionResponseDto>>), StatusCodes.Status200OK)]
    public async Task<ActionResult<Response<IReadOnlyList<QuestionResponseDto>>>> GetAll(CancellationToken cancellationToken)
    {
        if (await GetScopeAsync(cancellationToken) is not { } scope)
        {
            return AccessDenied<IReadOnlyList<QuestionResponseDto>>();
        }

        var items = await questionResponseService.GetByDepartmentsAsync(scope.ManageableDepartmentIds, cancellationToken);
        return OkResponse(items, "Question responses retrieved successfully");
    }

    /// <summary>
    /// Gets the responses of one question.
    /// </summary>
    /// <param name="questionId">Question ID.</param>
    /// <returns>The response IDs in display order, or 404 if the question is not in the caller's departments or has none.</returns>
    [HttpGet("{questionId:int:min(1)}")]
    [ClientCache]
    [AsmAuthorize(ModuleCode.QuestionsResponses, AccessType.View)]
    [ProducesResponseType(typeof(Response<QuestionResponseDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(Response<QuestionResponseDto>), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<Response<QuestionResponseDto>>> GetByQuestion([FromRoute] int questionId, CancellationToken cancellationToken)
    {
        if (await GetScopeAsync(cancellationToken) is not { } scope)
        {
            return AccessDenied<QuestionResponseDto>();
        }

        if (!await questionService.IsInDepartmentsAsync(questionId, scope.ManageableDepartmentIds, cancellationToken))
        {
            return HandleNotFound<QuestionResponseDto>(EntityName, "ID", questionId);
        }

        return await GetByIdOrNotFoundAsync(questionId, questionResponseService.GetByQuestionAsync, EntityName, "Question responses retrieved successfully", cancellationToken);
    }

    /// <summary>
    /// Lists the surveys that hold a question's responses. While any do, its responses can't be removed.
    /// </summary>
    /// <param name="questionId">Question ID.</param>
    /// <returns>The surveys, or 404 if the question is not in the caller's departments.</returns>
    [HttpGet("{questionId:int:min(1)}/surveys")]
    [ClientCache]
    [AsmAuthorize(ModuleCode.QuestionsResponses, AccessType.View)]
    [ProducesResponseType(typeof(Response<UsingSurveysDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(Response<UsingSurveysDto>), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<Response<UsingSurveysDto>>> GetSurveys([FromRoute] int questionId, CancellationToken cancellationToken)
    {
        if (await GetScopeAsync(cancellationToken) is not { } scope)
        {
            return AccessDenied<UsingSurveysDto>();
        }

        if (!await questionService.IsInDepartmentsAsync(questionId, scope.ManageableDepartmentIds, cancellationToken))
        {
            return HandleNotFound<UsingSurveysDto>(EntityName, "ID", questionId);
        }

        var surveys = await questionResponseService.GetSurveysAsync(questionId, scope.ManageableDepartmentIds, cancellationToken);
        return OkResponse(surveys, "Question response surveys retrieved successfully");
    }

    /// <summary>
    /// Assigns responses to a question that has none.
    /// </summary>
    /// <param name="createDto">The question and its responses in display order.</param>
    /// <returns>201 with the assignment, 400 if the question type takes no responses or a response is not the department's, 404 if the question is not in the caller's departments, or 409 if the question already has responses.</returns>
    [HttpPost]
    [Idempotent]
    [AsmAuthorize(ModuleCode.QuestionsResponses, AccessType.Create)]
    [ProducesResponseType(typeof(Response<QuestionResponseDto>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(Response<QuestionResponseDto>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(Response<QuestionResponseDto>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(Response<QuestionResponseDto>), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<Response<QuestionResponseDto>>> Create([FromBody] CreateQuestionResponseDto createDto, CancellationToken cancellationToken)
    {
        if (await GetScopeAsync(cancellationToken) is not { } scope)
        {
            return AccessDenied<QuestionResponseDto>();
        }

        if (!await questionService.IsInDepartmentsAsync(createDto.QuestionId, scope.ManageableDepartmentIds, cancellationToken))
        {
            return HandleNotFound<QuestionResponseDto>(EntityName, "ID", createDto.QuestionId);
        }

        return await CreateResourceOrErrorAsync(
            ct => questionResponseService.CreateAsync(createDto, ct),
            nameof(GetByQuestion),
            r => new { questionId = r.QuestionId },
            "Question responses created successfully",
            cancellationToken);
    }

    /// <summary>
    /// Replaces the responses of a question: the list sent is the complete, ordered set.
    /// </summary>
    /// <param name="questionId">Question ID.</param>
    /// <param name="updateDto">The responses in display order.</param>
    /// <returns>204, 400, 404 if the question is not in the caller's departments or has no responses yet, or 409 if the list leaves out a response of a question that surveys use.</returns>
    [HttpPut("{questionId:int:min(1)}")]
    [AsmAuthorize(ModuleCode.QuestionsResponses, AccessType.Update)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(Response<QuestionResponseDto>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(Response<QuestionResponseDto>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(Response<QuestionResponseDto>), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Update([FromRoute] int questionId, [FromBody] UpdateQuestionResponseDto updateDto, CancellationToken cancellationToken)
    {
        if (await GetScopeAsync(cancellationToken) is not { } scope)
        {
            return AccessDenied<QuestionResponseDto>();
        }

        if (!await questionService.IsInDepartmentsAsync(questionId, scope.ManageableDepartmentIds, cancellationToken))
        {
            return HandleNotFound<QuestionResponseDto>(EntityName, "ID", questionId);
        }

        return await UpdateOrNotFoundAsync(
            questionId,
            (id, ct) => questionResponseService.UpdateAsync(id, updateDto, ct),
            EntityName,
            cancellationToken);
    }

    /// <summary>
    /// Unassigns every response of a question; the responses themselves stay.
    /// </summary>
    /// <param name="questionId">Question ID.</param>
    /// <returns>204 (also when the question had none), 404 if the question is not in the caller's departments, or 409 if surveys use the question.</returns>
    [HttpDelete("{questionId:int:min(1)}")]
    [AsmAuthorize(ModuleCode.QuestionsResponses, AccessType.Delete)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(Response<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(Response<object>), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete([FromRoute] int questionId, CancellationToken cancellationToken)
    {
        if (await GetScopeAsync(cancellationToken) is not { } scope)
        {
            return AccessDenied<object>();
        }

        if (!await questionService.IsInDepartmentsAsync(questionId, scope.ManageableDepartmentIds, cancellationToken))
        {
            return HandleNotFound<object>(EntityName, "ID", questionId);
        }

        return await DeleteOrNotFoundAsync(questionId, questionResponseService.DeleteAsync, EntityName, cancellationToken);
    }

    /// <summary>The caller's own and ASM-granted departments (the caller is validated, and the scope cached for the request); null if not allowed.</summary>
    private Task<DepartmentAccessScope?> GetScopeAsync(CancellationToken cancellationToken)
    {
        return scopeProvider.GetScopeAsync(HttpContext, cancellationToken);
    }

    /// <summary>403 with generic text only: the reason is logged by the authorization handler, never returned.</summary>
    private ObjectResult AccessDenied<T>()
    {
        return ForbiddenResponse<T>("Access denied");
    }
}
