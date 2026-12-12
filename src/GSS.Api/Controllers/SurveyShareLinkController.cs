using Asp.Versioning;
using GSS.Api.Authorization;
using GSS.Api.Filters;
using GSS.Api.Models;
using GSS.Business.DTOs;
using GSS.Business.Services.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace GSS.Api.Controllers;

/// <summary>
/// A survey's share links: the addresses managers hand out so people can answer by signing in or, for public links,
/// without an account. A survey of a department the caller can't manage is answered like a missing one (404).
/// </summary>
[ApiController]
[ApiVersion("1")]
[Route("api/v{version:apiVersion}/surveys/{id:int:min(1)}/share-links")]
[Produces("application/json")]
public class SurveyShareLinkController(
    ISurveyService surveyService,
    ISurveyShareLinkService shareLinkService,
    IDepartmentAccessScopeProvider scopeProvider) : SurveyScopedControllerBase(surveyService, scopeProvider)
{
    private const string LinkEntityName = "Share link";

    /// <summary>
    /// Lists the survey's links with their addresses and response counts.
    /// </summary>
    /// <param name="id">Survey ID.</param>
    /// <returns>The links, oldest first, or 404.</returns>
    [HttpGet]
    [AsmAuthorize(ModuleCode.SurveyLinks, AccessType.Access)]
    [ProducesResponseType(typeof(Response<IReadOnlyList<SurveyShareLinkDto>>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(Response<IReadOnlyList<SurveyShareLinkDto>>), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<Response<IReadOnlyList<SurveyShareLinkDto>>>> List(
        [FromRoute] int id, CancellationToken cancellationToken)
    {
        if (await RejectSurveyAsync<IReadOnlyList<SurveyShareLinkDto>>(id, cancellationToken) is { } rejection)
        {
            return rejection;
        }

        // Not [ClientCache]: the response carries the secret addresses, so it is never kept by a browser (no-store).
        return await GetByIdOrNotFoundAsync(
            id, shareLinkService.ListAsync, SurveyEntityName, "Share links retrieved successfully", cancellationToken);
    }

    /// <summary>
    /// Makes a link to the published survey. The address is not in this response; it appears in the survey's later lists of links.
    /// </summary>
    /// <param name="id">Survey ID.</param>
    /// <param name="createDto">Who may answer, a label, and optional dates and response limit.</param>
    /// <returns>201 with the link, 400, 404, or 409 when the survey is not published or has a question that needs the respondent's position.</returns>
    [HttpPost]
    [Idempotent]
    [AsmAuthorize(ModuleCode.SurveyLinks, AccessType.Access)]
    [ProducesResponseType(typeof(Response<SurveyShareLinkDto>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(Response<SurveyShareLinkDto>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(Response<SurveyShareLinkDto>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(Response<SurveyShareLinkDto>), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<Response<SurveyShareLinkDto>>> Create(
        [FromRoute] int id, [FromBody] CreateSurveyShareLinkDto createDto, CancellationToken cancellationToken)
    {
        if (await RejectSurveyAsync<SurveyShareLinkDto>(id, cancellationToken) is { } rejection)
        {
            return rejection;
        }

        return await CreateResourceOrErrorAsync(
            ct => shareLinkService.CreateAsync(id, createDto, ct),
            nameof(List),
            _ => new { id },
            "Share link created successfully",
            cancellationToken);
    }

    /// <summary>
    /// Replaces a link's label, dates, response limit and active flag. Label and active flag are required; a date or
    /// limit left out means none, so sending it without them makes the link open-ended. The access mode and the address
    /// never change: to replace an address, revoke the link and make a new one.
    /// </summary>
    /// <param name="id">Survey ID.</param>
    /// <param name="linkId">Link ID.</param>
    /// <param name="updateDto">The new values of every editable field.</param>
    /// <returns>200 with the link, 400, or 404.</returns>
    [HttpPut("{linkId:int:min(1)}")]
    [AsmAuthorize(ModuleCode.SurveyLinks, AccessType.Access)]
    [ProducesResponseType(typeof(Response<SurveyShareLinkDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(Response<SurveyShareLinkDto>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(Response<SurveyShareLinkDto>), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<Response<SurveyShareLinkDto>>> Update(
        [FromRoute] int id, [FromRoute] int linkId, [FromBody] UpdateSurveyShareLinkDto updateDto, CancellationToken cancellationToken)
    {
        if (await RejectSurveyAsync<SurveyShareLinkDto>(id, cancellationToken) is { } rejection)
        {
            return rejection;
        }

        return await GetByPropertyOrNotFoundAsync(
            ct => shareLinkService.UpdateAsync(id, linkId, updateDto, ct),
            LinkEntityName,
            "ID",
            linkId,
            "Share link updated successfully",
            cancellationToken);
    }

    /// <summary>
    /// Deletes a link. Its address stops working; responses already made stay.
    /// </summary>
    /// <param name="id">Survey ID.</param>
    /// <param name="linkId">Link ID.</param>
    /// <returns>204 or 404.</returns>
    [HttpDelete("{linkId:int:min(1)}")]
    [AsmAuthorize(ModuleCode.SurveyLinks, AccessType.Access)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(Response<object>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(
        [FromRoute] int id, [FromRoute] int linkId, CancellationToken cancellationToken)
    {
        if (await RejectSurveyAsync<object>(id, cancellationToken) is { } rejection)
        {
            return rejection;
        }

        return await DeleteOrNotFoundAsync(
            linkId, (linkIdToDelete, ct) => shareLinkService.DeleteAsync(id, linkIdToDelete, ct), LinkEntityName, cancellationToken);
    }
}
