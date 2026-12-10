using Asp.Versioning;
using GSS.Api.Authorization;
using GSS.Api.Filters;
using GSS.Api.Models;
using GSS.Business.DTOs;
using GSS.Business.Services.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace GSS.Api.Controllers;

/// <summary>
/// Manages questions. A question belongs to a department: callers see and change only the questions of the
/// departments of their selected position and the departments ASM shares with it (x-app-department-id header plus department access). Another department's question is answered like a missing one
/// (404), so IDs cannot be probed.
/// </summary>
[ApiController]
[ApiVersion("1")]
[Route("api/v{version:apiVersion}/questions")]
[Produces("application/json")]
public class QuestionController(IQuestionService questionService, IDepartmentAccessScopeProvider scopeProvider) : ApiControllerBase
{
    private const string EntityName = "Question";

    /// <summary>
    /// Lists the questions of the caller's own and granted departments.
    /// </summary>
    /// <returns>Questions ordered by text; an empty list when there are none.</returns>
    [HttpGet]
    [ClientCache]
    [AsmAuthorize(ModuleCode.Questions, AccessType.View)]
    [ProducesResponseType(typeof(Response<IReadOnlyList<QuestionDto>>), StatusCodes.Status200OK)]
    public async Task<ActionResult<Response<IReadOnlyList<QuestionDto>>>> GetAll(CancellationToken cancellationToken)
    {
        if (await GetScopeAsync(cancellationToken) is not { } scope)
        {
            return AccessDenied<IReadOnlyList<QuestionDto>>();
        }

        var questions = await questionService.GetByDepartmentsAsync(scope.ManageableDepartmentIds, cancellationToken);
        return OkResponse(questions, "Questions retrieved successfully");
    }

    /// <summary>
    /// Lists the question types for the type picker.
    /// </summary>
    /// <returns>Question types in display order.</returns>
    [HttpGet("types")]
    [ClientCache]
    [AsmAuthorize(ModuleCode.Questions, AccessType.View)]
    [ProducesResponseType(typeof(Response<IReadOnlyList<QuestionTypeDto>>), StatusCodes.Status200OK)]
    public async Task<ActionResult<Response<IReadOnlyList<QuestionTypeDto>>>> GetTypes(CancellationToken cancellationToken)
    {
        var types = await questionService.GetQuestionTypesAsync(cancellationToken);
        return OkResponse(types, "Question types retrieved successfully");
    }

    /// <summary>
    /// Gets a question by ID.
    /// </summary>
    /// <param name="id">Question ID.</param>
    /// <returns>The question, or 404 if it does not exist or is not in the caller's departments.</returns>
    [HttpGet("{id:int:min(1)}")]
    [ClientCache]
    [AsmAuthorize(ModuleCode.Questions, AccessType.View)]
    [ProducesResponseType(typeof(Response<QuestionDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(Response<QuestionDto>), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<Response<QuestionDto>>> GetById([FromRoute] int id, CancellationToken cancellationToken)
    {
        if (await GetScopeAsync(cancellationToken) is not { } scope)
        {
            return AccessDenied<QuestionDto>();
        }

        if (!await questionService.IsInDepartmentsAsync(id, scope.ManageableDepartmentIds, cancellationToken))
        {
            return HandleNotFound<QuestionDto>(EntityName, "ID", id);
        }

        return await GetByIdOrNotFoundAsync(id, questionService.GetByIdAsync, EntityName, "Question retrieved successfully", cancellationToken);
    }

    /// <summary>
    /// Lists the surveys that use a question, to warn before changing it. While any do, its type and department can't be changed.
    /// </summary>
    /// <param name="id">Question ID.</param>
    /// <returns>The surveys, or 404 if the question does not exist or is not in the caller's departments.</returns>
    [HttpGet("{id:int:min(1)}/surveys")]
    [ClientCache]
    [AsmAuthorize(ModuleCode.Questions, AccessType.View)]
    [ProducesResponseType(typeof(Response<UsingSurveysDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(Response<UsingSurveysDto>), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<Response<UsingSurveysDto>>> GetSurveys([FromRoute] int id, CancellationToken cancellationToken)
    {
        if (await GetScopeAsync(cancellationToken) is not { } scope)
        {
            return AccessDenied<UsingSurveysDto>();
        }

        if (!await questionService.IsInDepartmentsAsync(id, scope.ManageableDepartmentIds, cancellationToken))
        {
            return HandleNotFound<UsingSurveysDto>(EntityName, "ID", id);
        }

        var surveys = await questionService.GetSurveysAsync(id, scope.ManageableDepartmentIds, cancellationToken);
        return OkResponse(surveys, "Question surveys retrieved successfully");
    }

    /// <summary>
    /// Creates a question. A single-checkbox question also gets its "Checked" and "Unchecked" options.
    /// </summary>
    /// <param name="createDto">question data.</param>
    /// <returns>201 with the created question, 400 (unknown question type), 404 if the department is not one of the caller's, or 409 for a duplicate question.</returns>
    [HttpPost]
    [Idempotent]
    [AsmAuthorize(ModuleCode.Questions, AccessType.Create)]
    [ProducesResponseType(typeof(Response<QuestionDto>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(Response<QuestionDto>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(Response<QuestionDto>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(Response<QuestionDto>), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<Response<QuestionDto>>> Create([FromBody] CreateQuestionDto createDto, CancellationToken cancellationToken)
    {
        if (await GetScopeAsync(cancellationToken) is not { } scope)
        {
            return AccessDenied<QuestionDto>();
        }

        if (!scope.ManageableDepartmentIds.Contains(createDto.DepartmentId))
        {
            return HandleNotFound<QuestionDto>("Department", "ID", createDto.DepartmentId);
        }

        return await CreateResourceOrErrorAsync(
            ct => questionService.CreateWithOptionsAsync(createDto, ct),
            nameof(GetById),
            r => new { id = r.QuestionId },
            "Question created successfully",
            cancellationToken);
    }

    /// <summary>
    /// Updates a question; omitted or null fields stay unchanged.
    /// </summary>
    /// <param name="id">Question ID.</param>
    /// <param name="updateDto">Update data.</param>
    /// <returns>204, 400, 404 if the question or the new department is not in the caller's departments, or 409 for a duplicate question or a new type or department for a question used by surveys.</returns>
    [HttpPut("{id:int:min(1)}")]
    [AsmAuthorize(ModuleCode.Questions, AccessType.Update)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(Response<QuestionDto>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(Response<QuestionDto>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(Response<QuestionDto>), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Update([FromRoute] int id, [FromBody] UpdateQuestionDto updateDto, CancellationToken cancellationToken)
    {
        if (await GetScopeAsync(cancellationToken) is not { } scope)
        {
            return AccessDenied<QuestionDto>();
        }

        if (!await questionService.IsInDepartmentsAsync(id, scope.ManageableDepartmentIds, cancellationToken))
        {
            return HandleNotFound<QuestionDto>(EntityName, "ID", id);
        }

        if (updateDto.DepartmentId is { } departmentId && !scope.ManageableDepartmentIds.Contains(departmentId))
        {
            return HandleNotFound<QuestionDto>("Department", "ID", departmentId);
        }

        return await UpdateOrNotFoundAsync(
            id,
            (identifier, ct) => questionService.UpdateWithOptionsAsync(identifier, updateDto, ct),
            EntityName,
            cancellationToken);
    }

    /// <summary>
    /// Soft-deletes a question.
    /// </summary>
    /// <param name="id">Question ID.</param>
    /// <returns>204, 404 if it does not exist, is already deleted or is not in the caller's departments, or 409 if the question has active survey templates or collected answers.</returns>
    [HttpDelete("{id:int:min(1)}")]
    [AsmAuthorize(ModuleCode.Questions, AccessType.Delete)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(Response<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(Response<object>), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete([FromRoute] int id, CancellationToken cancellationToken)
    {
        if (await GetScopeAsync(cancellationToken) is not { } scope)
        {
            return AccessDenied<object>();
        }

        if (!await questionService.IsInDepartmentsAsync(id, scope.ManageableDepartmentIds, cancellationToken))
        {
            return HandleNotFound<object>(EntityName, "ID", id);
        }

        return await DeleteOrNotFoundAsync(id, questionService.DeleteAsync, EntityName, cancellationToken);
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
