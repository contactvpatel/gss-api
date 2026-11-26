using Asp.Versioning;
using GSS.Api.Authorization;
using GSS.Api.Filters;
using GSS.Api.Models;
using GSS.Business.DTOs;
using GSS.Business.Services.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace GSS.Api.Controllers;

/// <summary>
/// Builds a survey's question list: pick questions from the question bank, set each one's options and arrange them one
/// or two per row. Questions and responses themselves are managed through their own endpoints. A survey of a department
/// the caller can't manage is answered like a missing one (404).
/// </summary>
[ApiController]
[ApiVersion("1")]
[Route("api/v{version:apiVersion}/surveys/{id:int:min(1)}")]
[Produces("application/json")]
public class SurveyQuestionController(
    ISurveyService surveyService,
    ISurveyQuestionService surveyQuestionService,
    IDepartmentAccessScopeProvider scopeProvider) : ApiControllerBase
{
    private const string SurveyEntityName = "Survey";
    private const string QuestionEntityName = "Survey question";

    /// <summary>
    /// Lists the question bank: the questions of the survey's department that are not on the survey.
    /// </summary>
    /// <param name="id">Survey ID.</param>
    /// <returns>Questions with their responses, ordered by text; an empty list when there are none; or 404.</returns>
    [HttpGet("available-questions")]
    [ClientCache]
    [AsmAuthorize(ModuleCode.Surveys, AccessType.View)]
    [ProducesResponseType(typeof(Response<IReadOnlyList<AvailableQuestionDto>>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(Response<IReadOnlyList<AvailableQuestionDto>>), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<Response<IReadOnlyList<AvailableQuestionDto>>>> GetAvailableQuestions(
        [FromRoute] int id, CancellationToken cancellationToken)
    {
        if (await RejectSurveyAsync<IReadOnlyList<AvailableQuestionDto>>(id, cancellationToken) is { } rejection)
        {
            return rejection;
        }

        return await GetByIdOrNotFoundAsync(
            id, surveyQuestionService.GetAvailableAsync, SurveyEntityName, "Available questions retrieved successfully", cancellationToken);
    }

    /// <summary>
    /// Lists the survey's questions in layout order.
    /// </summary>
    /// <param name="id">Survey ID.</param>
    /// <returns>Questions with their row numbers, responses and validations; an empty list when there are none; or 404.</returns>
    [HttpGet("questions")]
    [ClientCache]
    [AsmAuthorize(ModuleCode.Surveys, AccessType.View)]
    [ProducesResponseType(typeof(Response<IReadOnlyList<SurveyQuestionDto>>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(Response<IReadOnlyList<SurveyQuestionDto>>), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<Response<IReadOnlyList<SurveyQuestionDto>>>> GetQuestions(
        [FromRoute] int id, CancellationToken cancellationToken)
    {
        if (await RejectSurveyAsync<IReadOnlyList<SurveyQuestionDto>>(id, cancellationToken) is { } rejection)
        {
            return rejection;
        }

        return await GetByIdOrNotFoundAsync(
            id, surveyQuestionService.GetAsync, SurveyEntityName, "Survey questions retrieved successfully", cancellationToken);
    }

    /// <summary>
    /// Adds questions from the question bank, optional and one per row, after the last question of the chosen section,
    /// or at the end of the survey when the section has no question yet.
    /// </summary>
    /// <param name="id">Survey ID.</param>
    /// <param name="addDto">Questions to add and the section to add them under.</param>
    /// <returns>201 with the added questions, 400 (unknown question or section), 404, or 409 when a question is already on the survey.</returns>
    [HttpPost("questions")]
    [Idempotent]
    [AsmAuthorize(ModuleCode.Surveys, AccessType.Update)]
    [ProducesResponseType(typeof(Response<IReadOnlyList<SurveyQuestionDto>>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(Response<IReadOnlyList<SurveyQuestionDto>>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(Response<IReadOnlyList<SurveyQuestionDto>>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(Response<IReadOnlyList<SurveyQuestionDto>>), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<Response<IReadOnlyList<SurveyQuestionDto>>>> AddQuestions(
        [FromRoute] int id, [FromBody] AddSurveyQuestionsDto addDto, CancellationToken cancellationToken)
    {
        if (await RejectSurveyAsync<IReadOnlyList<SurveyQuestionDto>>(id, cancellationToken) is { } rejection)
        {
            return rejection;
        }

        return await CreateBatchOrErrorAsync(
            ct => surveyQuestionService.AddAsync(id, addDto, ct),
            "Questions added successfully",
            cancellationToken);
    }

    /// <summary>
    /// Replaces a survey question's settings and validations.
    /// </summary>
    /// <param name="id">Survey ID.</param>
    /// <param name="surveyTemplateId">ID of the question on this survey.</param>
    /// <param name="updateDto">All settings of the question.</param>
    /// <returns>204, 400, 404, or 409 when the question changed meanwhile.</returns>
    [HttpPut("questions/{surveyTemplateId:int:min(1)}")]
    [AsmAuthorize(ModuleCode.Surveys, AccessType.Update)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(Response<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(Response<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(Response<object>), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> UpdateQuestion(
        [FromRoute] int id,
        [FromRoute] int surveyTemplateId,
        [FromBody] UpdateSurveyQuestionDto updateDto,
        CancellationToken cancellationToken)
    {
        if (await RejectSurveyAsync<object>(id, cancellationToken) is { } rejection)
        {
            return rejection;
        }

        return await UpdateOrNotFoundAsync(
            surveyTemplateId,
            (templateId, ct) => surveyQuestionService.UpdateAsync(id, templateId, updateDto, ct),
            QuestionEntityName,
            cancellationToken);
    }

    /// <summary>
    /// Removes a question from the survey. The question stays in the question bank.
    /// </summary>
    /// <param name="id">Survey ID.</param>
    /// <param name="surveyTemplateId">ID of the question on this survey.</param>
    /// <returns>204 (also when already removed), 404, or 409 when a field rule uses the question.</returns>
    [HttpDelete("questions/{surveyTemplateId:int:min(1)}")]
    [AsmAuthorize(ModuleCode.Surveys, AccessType.Update)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(Response<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(Response<object>), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> DeleteQuestion(
        [FromRoute] int id, [FromRoute] int surveyTemplateId, CancellationToken cancellationToken)
    {
        if (await RejectSurveyAsync<object>(id, cancellationToken) is { } rejection)
        {
            return rejection;
        }

        return await DeleteOrNotFoundAsync(
            surveyTemplateId,
            (templateId, ct) => surveyQuestionService.DeleteAsync(id, templateId, ct),
            QuestionEntityName,
            cancellationToken);
    }

    /// <summary>
    /// Saves the order, sections and rows of all the survey's questions.
    /// </summary>
    /// <param name="id">Survey ID.</param>
    /// <param name="layoutDto">Every row, first to last.</param>
    /// <returns>204, 400, 404, or 409 when the survey's questions changed meanwhile.</returns>
    [HttpPut("layout")]
    [AsmAuthorize(ModuleCode.Surveys, AccessType.Update)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(Response<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(Response<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(Response<object>), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> SaveLayout(
        [FromRoute] int id, [FromBody] SurveyLayoutDto layoutDto, CancellationToken cancellationToken)
    {
        if (await RejectSurveyAsync<object>(id, cancellationToken) is { } rejection)
        {
            return rejection;
        }

        return await UpdateOrNotFoundAsync(
            id,
            (surveyId, ct) => surveyQuestionService.SaveLayoutAsync(surveyId, layoutDto, ct),
            SurveyEntityName,
            cancellationToken);
    }

    /// <summary>
    /// 403 when the caller is not allowed (generic text: the reason is logged, never returned), 404 when the survey is
    /// not one of the caller's departments' surveys, else null.
    /// </summary>
    private async Task<ObjectResult?> RejectSurveyAsync<T>(int surveyId, CancellationToken cancellationToken)
    {
        if (await scopeProvider.GetScopeAsync(HttpContext, cancellationToken) is not { } scope)
        {
            return ForbiddenResponse<T>("Access denied");
        }

        return await surveyService.IsInDepartmentsAsync(surveyId, scope.ManageableDepartmentIds, cancellationToken)
            ? null
            : HandleNotFound<T>(SurveyEntityName, "ID", surveyId);
    }
}
