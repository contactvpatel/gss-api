namespace GSS.Core.Interfaces.Services;

/// <summary>
/// Sends a survey completion to a host application's hook (EMS <c>Hook/EventSurveyCompletion</c>, ERS
/// <c>GssSurvey/EventSurveyCompletion</c>), with that host's headers.
/// </summary>
public interface ISurveyCallbackService
{
    /// <summary>True when a hook is configured for the application.</summary>
    bool IsConfigured(Guid applicationId);

    /// <summary>
    /// POSTs the JSON body to the application's hook. Returns normally on a 2xx answer.
    /// </summary>
    /// <exception cref="InvalidOperationException">No hook is configured for the application.</exception>
    /// <exception cref="Exceptions.ExternalServiceException">The host did not answer 2xx, or could not be reached.</exception>
    Task SendAsync(Guid applicationId, string payloadJson, CancellationToken cancellationToken = default);
}
