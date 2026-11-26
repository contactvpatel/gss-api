using GSS.Api.Authorization;
using GSS.Business.Services.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace GSS.Api.Controllers;

/// <summary>
/// Base of the controllers under one survey: a survey of a department the caller can't manage is answered like a
/// missing one.
/// </summary>
public abstract class SurveyScopedControllerBase(
    ISurveyService surveyService,
    IDepartmentAccessScopeProvider scopeProvider) : ApiControllerBase
{
    /// <summary>Entity name of a survey in 404 responses.</summary>
    protected const string SurveyEntityName = "Survey";

    /// <summary>
    /// 403 when the caller is not allowed (generic text: the reason is logged, never returned), 404 when the survey is
    /// not one of the caller's departments' surveys, else null.
    /// </summary>
    protected async Task<ObjectResult?> RejectSurveyAsync<T>(int surveyId, CancellationToken cancellationToken)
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
