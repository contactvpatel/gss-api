using Asp.Versioning;
using GSS.Api.Authorization;
using GSS.Api.Filters;
using GSS.Api.Models;
using GSS.Business.DTOs;
using GSS.Business.Services.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace GSS.Api.Controllers;

/// <summary>
/// Manages regular expressions: reusable patterns that survey questions apply to answers. They are shared by all
/// departments, so access is decided by the module permission alone.
/// </summary>
[ApiController]
[ApiVersion("1")]
[Route("api/v{version:apiVersion}/regular-expressions")]
[Produces("application/json")]
public class RegularExpressionController(IRegularExpressionService regularExpressionService, IDepartmentAccessScopeProvider scopeProvider) : ApiControllerBase
{
    private const string EntityName = "Regular expression";

    /// <summary>
    /// Lists all regular expressions.
    /// </summary>
    /// <returns>Regular expressions ordered by ID; an empty list when there are none.</returns>
    [HttpGet]
    [ClientCache]
    [AsmAuthorize(ModuleCode.RegularExpressions, AccessType.View)]
    [ProducesResponseType(typeof(Response<IReadOnlyList<RegularExpressionDto>>), StatusCodes.Status200OK)]
    public async Task<ActionResult<Response<IReadOnlyList<RegularExpressionDto>>>> GetAll(CancellationToken cancellationToken)
    {
        var items = await regularExpressionService.GetAllAsync(cancellationToken);
        return OkResponse(items, "Regular Expressions retrieved successfully");
    }

    /// <summary>
    /// Gets a regular expression by ID.
    /// </summary>
    /// <param name="id">Regular expression ID.</param>
    /// <returns>The regular expression, or 404 if it does not exist.</returns>
    [HttpGet("{id:int:min(1)}")]
    [ClientCache]
    [AsmAuthorize(ModuleCode.RegularExpressions, AccessType.View)]
    [ProducesResponseType(typeof(Response<RegularExpressionDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(Response<RegularExpressionDto>), StatusCodes.Status404NotFound)]
    public Task<ActionResult<Response<RegularExpressionDto>>> GetById([FromRoute] int id, CancellationToken cancellationToken)
    {
        return GetByIdOrNotFoundAsync(id, regularExpressionService.GetByIdAsync, EntityName, "Regular expression retrieved successfully", cancellationToken);
    }

    /// <summary>
    /// Lists the surveys that use a regular expression.
    /// </summary>
    /// <param name="id">Regular expression ID.</param>
    /// <returns>The surveys, or 404 if the regular expression does not exist. Surveys of departments the caller cannot manage are only counted.</returns>
    [HttpGet("{id:int:min(1)}/surveys")]
    [ClientCache]
    [AsmAuthorize(ModuleCode.RegularExpressions, AccessType.View)]
    [ProducesResponseType(typeof(Response<UsingSurveysDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(Response<UsingSurveysDto>), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<Response<UsingSurveysDto>>> GetSurveys([FromRoute] int id, CancellationToken cancellationToken)
    {
        if (await scopeProvider.GetScopeAsync(HttpContext, cancellationToken) is not { } scope)
        {
            return ForbiddenResponse<UsingSurveysDto>("Access denied");
        }

        var expression = await regularExpressionService.GetByIdAsync(id, cancellationToken);
        if (expression.IsNotFound)
        {
            return HandleNotFound<UsingSurveysDto>(EntityName, "ID", id);
        }

        var surveys = await regularExpressionService.GetSurveysAsync(id, scope.ManageableDepartmentIds, cancellationToken);
        return OkResponse(surveys, "Regular expression surveys retrieved successfully");
    }

    /// <summary>
    /// Creates a regular expression.
    /// </summary>
    /// <param name="createDto">Regular expression data.</param>
    /// <returns>201 with the created regular expression, 400, or 409 for a duplicate name.</returns>
    [HttpPost]
    [Idempotent]
    [AsmAuthorize(ModuleCode.RegularExpressions, AccessType.Create)]
    [ProducesResponseType(typeof(Response<RegularExpressionDto>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(Response<RegularExpressionDto>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(Response<RegularExpressionDto>), StatusCodes.Status409Conflict)]
    public Task<ActionResult<Response<RegularExpressionDto>>> Create([FromBody] CreateRegularExpressionDto createDto, CancellationToken cancellationToken)
    {
        return CreateResourceOrErrorAsync(
            ct => regularExpressionService.CreateAsync(createDto, ct),
            nameof(GetById),
            r => new { id = r.RegularExpressionId },
            "Regular expression created successfully",
            cancellationToken);
    }

    /// <summary>
    /// Updates a regular expression; omitted or null fields stay unchanged.
    /// </summary>
    /// <param name="id">Regular expression ID.</param>
    /// <param name="updateDto">Update data.</param>
    /// <returns>204, 400, 404, or 409 for a duplicate name.</returns>
    [HttpPut("{id:int:min(1)}")]
    [AsmAuthorize(ModuleCode.RegularExpressions, AccessType.Update)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(Response<RegularExpressionDto>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(Response<RegularExpressionDto>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(Response<RegularExpressionDto>), StatusCodes.Status409Conflict)]
    public Task<IActionResult> Update([FromRoute] int id, [FromBody] UpdateRegularExpressionDto updateDto, CancellationToken cancellationToken)
    {
        return UpdateOrNotFoundAsync(
            id,
            (identifier, ct) => regularExpressionService.UpdateAsync(identifier, updateDto, ct),
            EntityName,
            cancellationToken);
    }

    /// <summary>
    /// Soft-deletes a regular expression.
    /// </summary>
    /// <param name="id">Regular expression ID.</param>
    /// <returns>204 (also when already deleted), 404, or 409 if active survey templates use it.</returns>
    [HttpDelete("{id:int:min(1)}")]
    [AsmAuthorize(ModuleCode.RegularExpressions, AccessType.Delete)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(Response<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(Response<object>), StatusCodes.Status409Conflict)]
    public Task<IActionResult> Delete([FromRoute] int id, CancellationToken cancellationToken)
    {
        return DeleteOrNotFoundAsync(id, regularExpressionService.DeleteAsync, EntityName, cancellationToken);
    }
}
