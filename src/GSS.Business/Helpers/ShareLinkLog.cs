using Microsoft.Extensions.Logging;

namespace GSS.Business.Helpers;

/// <summary>Source-generated share link logs (EventIds 3300+). Never carries a token or its cipher.</summary>
internal static partial class ShareLinkLog
{
    [LoggerMessage(EventId = 3300, Level = LogLevel.Information, Message = "Share link {ShareLinkId} created for survey {SurveyId} ({AccessMode})")]
    public static partial void Created(this ILogger logger, int shareLinkId, int surveyId, string accessMode);

    [LoggerMessage(EventId = 3301, Level = LogLevel.Information, Message = "Share link {ShareLinkId} of survey {SurveyId} updated")]
    public static partial void Updated(this ILogger logger, int shareLinkId, int surveyId);

    [LoggerMessage(EventId = 3302, Level = LogLevel.Information, Message = "Share link {ShareLinkId} of survey {SurveyId} deleted")]
    public static partial void Deleted(this ILogger logger, int shareLinkId, int surveyId);

    [LoggerMessage(EventId = 3303, Level = LogLevel.Warning, Message = "Share link {ShareLinkId} can't show its address: key version {KeyVersion} is not configured or the cipher does not match")]
    public static partial void UrlUnavailable(this ILogger logger, int shareLinkId, byte keyVersion);

    [LoggerMessage(EventId = 3304, Level = LogLevel.Information, Message = "Share link {ShareLinkId} of survey {SurveyId} opened (has response: {HasResponse}); the launch key is a credential and is never logged")]
    public static partial void Opened(this ILogger logger, int shareLinkId, int surveyId, bool hasResponse);

    [LoggerMessage(EventId = 3305, Level = LogLevel.Information, Message = "Share link {ShareLinkId} of survey {SurveyId} refused a new response: {State}")]
    public static partial void NewResponseRefused(this ILogger logger, int shareLinkId, int surveyId, string state);

    [LoggerMessage(EventId = 3306, Level = LogLevel.Information, Message = "Public share link {ShareLinkId} of survey {SurveyId} not opened: the CAPTCHA was refused")]
    public static partial void CaptchaRefused(this ILogger logger, int shareLinkId, int surveyId);
}
