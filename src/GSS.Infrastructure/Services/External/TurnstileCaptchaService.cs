using System.Text.Json;
using GSS.Core.Exceptions;
using GSS.Core.Interfaces.Services;
using GSS.Core.Models;
using GSS.Infrastructure.Helpers;
using GSS.Infrastructure.Interfaces;
using GSS.Util.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GSS.Infrastructure.Services.External;

/// <summary>
/// Cloudflare Turnstile server-side validation (<c>siteverify</c>): the secret, the browser's token and the client IP
/// posted as a form. Only <c>success: true</c> passes. A refused token fails; anything that is not a verdict on the
/// token (no answer, a non-2xx answer, a timeout, an unreadable body, our own secret refused, the provider's internal
/// error) is <see cref="CaptchaResult.Unavailable"/>, so the public open fails closed. Neither the secret nor the token
/// is ever logged, and neither is an upstream error body, which could echo them. POSTs are never retried by the
/// resilience pipeline: a Turnstile token is single-use.
/// </summary>
// Named *Service for the Infrastructure external-client naming rule; implements Core's ICaptchaVerifier.
public partial class TurnstileCaptchaService(
    HttpClient httpClient,
    IDapperTransactionManager transactionManager,
    IOptions<CaptchaOptions> options,
    ILogger<TurnstileCaptchaService> logger)
    : HttpServiceBase(httpClient, transactionManager, logger, nameof(TurnstileCaptchaService)), ICaptchaVerifier
{
    /// <summary>Error codes that say nothing about the respondent's token: the secret is wrong, or the provider failed.</summary>
    private static readonly HashSet<string> ProviderErrorCodes = new(StringComparer.Ordinal)
    {
        "missing-input-secret",
        "invalid-input-secret",
        "internal-error"
    };

    /// <inheritdoc />
    public async Task<CaptchaResult> VerifyAsync(string captchaToken, string? clientIp, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(captchaToken);
        CaptchaOptions settings = options.Value;
        List<KeyValuePair<string, string>> form =
        [
            new("secret", settings.SecretKey),
            new("response", captchaToken)
        ];
        if (!string.IsNullOrWhiteSpace(clientIp))
        {
            form.Add(new("remoteip", clientIp));
        }

        try
        {
            return await PostFormAsync(settings.VerifyUrl, form, null, ReadVerdictAsync, cancellationToken).ConfigureAwait(false);
        }
        catch (ExternalServiceException ex) when (!cancellationToken.IsCancellationRequested)
        {
            // The exception's message can carry the upstream's error body, so only its kind and status are logged.
            LogUnavailable(ex.Failure.ToString(), (int?)ex.StatusCode);
            return CaptchaResult.Unavailable;
        }
        catch (HttpRequestException ex) when (!cancellationToken.IsCancellationRequested)
        {
            LogUnavailable(nameof(ExternalServiceFailure.Failed), (int?)ex.StatusCode);
            return CaptchaResult.Unavailable;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // Cancelled without the caller asking: the client's own timeout.
            LogUnavailable(nameof(ExternalServiceFailure.Timeout), null);
            return CaptchaResult.Unavailable;
        }
    }

    private async Task<CaptchaResult> ReadVerdictAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        JsonDocument document;
        try
        {
            using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken).ConfigureAwait(false);
        }
        catch (JsonException)
        {
            LogUnreadable();
            return CaptchaResult.Unavailable;
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("success", out var success)
                || success.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            {
                LogUnreadable();
                return CaptchaResult.Unavailable;
            }

            if (success.GetBoolean())
            {
                return CaptchaResult.Passed;
            }

            string[] codes = ErrorCodes(root);
            string shown = string.Join(",", codes);
            if (codes.Any(ProviderErrorCodes.Contains))
            {
                LogProviderError(shown);
                return CaptchaResult.Unavailable;
            }

            LogRefused(shown);
            return CaptchaResult.Failed;
        }
    }

    /// <summary>The provider's error codes, keeping only short code-like values (never free text).</summary>
    private static string[] ErrorCodes(JsonElement root)
    {
        if (!root.TryGetProperty("error-codes", out var codes) || codes.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        return [.. codes.EnumerateArray()
            .Where(c => c.ValueKind == JsonValueKind.String)
            .Select(c => c.GetString()!)
            .Where(c => c.Length <= 40 && c.All(ch => char.IsAsciiLetterLower(ch) || ch == '-'))];
    }

    [LoggerMessage(EventId = 1500, Level = LogLevel.Information, Message = "CAPTCHA token refused ({ErrorCodes})")]
    private partial void LogRefused(string errorCodes);

    [LoggerMessage(EventId = 1501, Level = LogLevel.Error,
        Message = "CAPTCHA provider refused the request itself ({ErrorCodes}): check Captcha:SecretKey; public links cannot open")]
    private partial void LogProviderError(string errorCodes);

    [LoggerMessage(EventId = 1502, Level = LogLevel.Warning, Message = "CAPTCHA provider unavailable ({Failure}, status {StatusCode}); public links cannot open")]
    private partial void LogUnavailable(string failure, int? statusCode);

    [LoggerMessage(EventId = 1503, Level = LogLevel.Warning, Message = "CAPTCHA provider answered something unreadable; public links cannot open")]
    private partial void LogUnreadable();
}
