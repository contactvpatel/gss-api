using Asp.Versioning;
using GSS.Api.Authorization;
using GSS.Api.Filters;
using GSS.Api.Models;
using GSS.Business.DTOs;
using GSS.Business.Services.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace GSS.Api.Controllers;

/// <summary>
/// A survey's field rules: conditions on answers that show or hide other questions. A survey of a department the
/// caller can't manage is answered like a missing one (404).
/// </summary>
[ApiController]
[ApiVersion("1")]
[Route("api/v{version:apiVersion}/surveys/{id:int:min(1)}/rules")]
[Produces("application/json")]
public class SurveyFieldRuleController(
    ISurveyService surveyService,
    ISurveyFieldRuleService surveyFieldRuleService,
    IDepartmentAccessScopeProvider scopeProvider) : SurveyScopedControllerBase(surveyService, scopeProvider)
{
    private const string RuleEntityName = "Field rule";

    /// <summary>
    /// Lists the survey's field rules by name, with their conditions and actions.
    /// </summary>
    /// <param name="id">Survey ID.</param>
    /// <returns>The rules; an empty list when there are none; or 404.</returns>
    [HttpGet]
    [ClientCache]
    [AsmAuthorize(ModuleCode.Surveys, AccessType.View)]
    [ProducesResponseType(typeof(Response<IReadOnlyList<SurveyFieldRuleDto>>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(Response<IReadOnlyList<SurveyFieldRuleDto>>), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<Response<IReadOnlyList<SurveyFieldRuleDto>>>> GetRules(
        [FromRoute] int id, CancellationToken cancellationToken)
    {
        if (await RejectSurveyAsync<IReadOnlyList<SurveyFieldRuleDto>>(id, cancellationToken) is { } rejection)
        {
            return rejection;
        }

        return await GetByIdOrNotFoundAsync(
            id, surveyFieldRuleService.GetAsync, SurveyEntityName, "Field rules retrieved successfully", cancellationToken);
    }

    /// <summary>
    /// Creates a field rule.
    /// </summary>
    /// <param name="id">Survey ID.</param>
    /// <param name="saveDto">The whole rule.</param>
    /// <returns>201 with the rule, 400 (a row that breaks a rule, or an unknown code), or 404.</returns>
    [HttpPost]
    [Idempotent]
    [AsmAuthorize(ModuleCode.Surveys, AccessType.Update)]
    [ProducesResponseType(typeof(Response<SurveyFieldRuleDto>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(Response<SurveyFieldRuleDto>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(Response<SurveyFieldRuleDto>), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<Response<SurveyFieldRuleDto>>> CreateRule(
        [FromRoute] int id, [FromBody] SaveSurveyFieldRuleDto saveDto, CancellationToken cancellationToken)
    {
        if (await RejectSurveyAsync<SurveyFieldRuleDto>(id, cancellationToken) is { } rejection)
        {
            return rejection;
        }

        return await CreateResourceOrErrorAsync(
            ct => surveyFieldRuleService.CreateAsync(id, saveDto, ct),
            nameof(GetRules),
            _ => new { id },
            "Field rule created successfully",
            cancellationToken);
    }

    /// <summary>
    /// Replaces a field rule. Conditions and actions sent unchanged are kept as they are, and a rule switched off stays off.
    /// </summary>
    /// <param name="id">Survey ID.</param>
    /// <param name="ruleId">ID of the rule on this survey.</param>
    /// <param name="saveDto">The whole rule.</param>
    /// <returns>204, 400, or 404.</returns>
    [HttpPut("{ruleId:int:min(1)}")]
    [AsmAuthorize(ModuleCode.Surveys, AccessType.Update)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(Response<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(Response<object>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UpdateRule(
        [FromRoute] int id,
        [FromRoute] int ruleId,
        [FromBody] SaveSurveyFieldRuleDto saveDto,
        CancellationToken cancellationToken)
    {
        if (await RejectSurveyAsync<object>(id, cancellationToken) is { } rejection)
        {
            return rejection;
        }

        return await UpdateOrNotFoundAsync(
            ruleId,
            (surveyFieldRuleId, ct) => surveyFieldRuleService.UpdateAsync(id, surveyFieldRuleId, saveDto, ct),
            RuleEntityName,
            cancellationToken);
    }

    /// <summary>
    /// Switches a field rule on, so it shows or hides its questions again.
    /// </summary>
    /// <param name="id">Survey ID.</param>
    /// <param name="ruleId">ID of the rule on this survey.</param>
    /// <returns>204 (also when already on) or 404.</returns>
    [HttpPost("{ruleId:int:min(1)}/enable")]
    [AsmAuthorize(ModuleCode.Surveys, AccessType.Update)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(Response<object>), StatusCodes.Status404NotFound)]
    public Task<IActionResult> EnableRule([FromRoute] int id, [FromRoute] int ruleId, CancellationToken cancellationToken)
    {
        return SetActiveAsync(id, ruleId, active: true, cancellationToken);
    }

    /// <summary>
    /// Switches a field rule off without deleting it: it is kept, but shows or hides nothing.
    /// </summary>
    /// <param name="id">Survey ID.</param>
    /// <param name="ruleId">ID of the rule on this survey.</param>
    /// <returns>204 (also when already off) or 404.</returns>
    [HttpPost("{ruleId:int:min(1)}/disable")]
    [AsmAuthorize(ModuleCode.Surveys, AccessType.Update)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(Response<object>), StatusCodes.Status404NotFound)]
    public Task<IActionResult> DisableRule([FromRoute] int id, [FromRoute] int ruleId, CancellationToken cancellationToken)
    {
        return SetActiveAsync(id, ruleId, active: false, cancellationToken);
    }

    /// <summary>
    /// Deletes a field rule with its conditions and actions.
    /// </summary>
    /// <param name="id">Survey ID.</param>
    /// <param name="ruleId">ID of the rule on this survey.</param>
    /// <returns>204 (also when already deleted) or 404.</returns>
    [HttpDelete("{ruleId:int:min(1)}")]
    [AsmAuthorize(ModuleCode.Surveys, AccessType.Update)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(Response<object>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteRule(
        [FromRoute] int id, [FromRoute] int ruleId, CancellationToken cancellationToken)
    {
        if (await RejectSurveyAsync<object>(id, cancellationToken) is { } rejection)
        {
            return rejection;
        }

        return await DeleteOrNotFoundAsync(
            ruleId,
            (surveyFieldRuleId, ct) => surveyFieldRuleService.DeleteAsync(id, surveyFieldRuleId, ct),
            RuleEntityName,
            cancellationToken);
    }

    private async Task<IActionResult> SetActiveAsync(int id, int ruleId, bool active, CancellationToken cancellationToken)
    {
        if (await RejectSurveyAsync<object>(id, cancellationToken) is { } rejection)
        {
            return rejection;
        }

        return await UpdateOrNotFoundAsync(
            ruleId,
            (surveyFieldRuleId, ct) => surveyFieldRuleService.SetActiveAsync(id, surveyFieldRuleId, active, ct),
            RuleEntityName,
            cancellationToken);
    }
}
