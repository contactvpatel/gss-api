using System.Text;
using GSS.Core.Interfaces.Services;
using GSS.Infrastructure.Helpers;
using GSS.Infrastructure.Interfaces;
using GSS.Util.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GSS.Infrastructure.Services.External;

/// <summary>
/// Survey completion hooks of host applications. One client for every host: each call names the host's absolute URL
/// and adds that host's headers. POSTs are never retried by the resilience pipeline; the outbox retries.
/// </summary>
public class SurveyCallbackService(
    HttpClient httpClient,
    IDapperTransactionManager transactionManager,
    IOptions<SurveyCallbackOptions> options,
    ILogger<SurveyCallbackService> logger)
    : HttpServiceBase(httpClient, transactionManager, logger, nameof(SurveyCallbackService)), ISurveyCallbackService
{
    /// <inheritdoc />
    public bool IsConfigured(Guid applicationId)
    {
        return Find(applicationId) is not null;
    }

    /// <inheritdoc />
    public async Task SendAsync(Guid applicationId, string payloadJson, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(payloadJson);
        var application = Find(applicationId)
            ?? throw new InvalidOperationException($"No survey callback is configured for application {applicationId}.");

        string endpoint = new Uri(WithTrailingSlash(application.Url), application.Endpoint).AbsoluteUri;
        await PostWithoutBodyAsync(endpoint, request =>
        {
            request.Content = new StringContent(payloadJson, Encoding.UTF8, "application/json");
            foreach ((string name, string value) in application.Headers)
            {
                request.Headers.TryAddWithoutValidation(name, value);
            }
        }, cancellationToken).ConfigureAwait(false);
    }

    private SurveyCallbackApplication? Find(Guid applicationId)
    {
        return options.Value.Applications.FirstOrDefault(a => a.ApplicationId == applicationId);
    }

    /// <summary>A relative endpoint resolves against the base's last "/".</summary>
    private static Uri WithTrailingSlash(string url)
    {
        return new Uri(url.EndsWith('/') ? url : url + "/", UriKind.Absolute);
    }
}
