using System.Diagnostics;
using System.Text.RegularExpressions;
using OpenTelemetry.Instrumentation.AspNetCore;
using Serilog.Core;
using Serilog.Events;

namespace GSS.Api.Helpers;

/// <summary>
/// Keeps share link tokens and launch keys out of request logs and trace tags. Both are credentials that travel in the
/// URL path (<c>/share-links/{token}</c>, <c>/launches/{key}</c>, <c>/public-launches/{key}</c>), and the framework logs
/// and traces the raw path. Redaction replaces the segment in every string log property (the hosting "Request starting"
/// and "Request finished" lines and the request scope) and in the <c>url.path</c> and <c>url.full</c> trace tags.
/// </summary>
public static partial class ShareLinkTokenRedaction
{
    /// <summary>What replaces a credential segment.</summary>
    public const string Replacement = "[redacted]";

    /// <summary>The log property and trace tag names the credentials appear in on a trace span.</summary>
    private static readonly string[] SpanTags = ["url.path", "url.full"];

    /// <summary>The text with every share link token and launch key segment replaced.</summary>
    public static string? Redact(string? text)
    {
        if (string.IsNullOrEmpty(text) || !(text.Contains("/share-links/", StringComparison.OrdinalIgnoreCase)
            || text.Contains("launches/", StringComparison.OrdinalIgnoreCase)))
        {
            return text;
        }

        return LaunchKeySegment().Replace(TokenSegment().Replace(text, "${1}" + Replacement), "${1}" + Replacement);
    }

    /// <summary>
    /// Wraps the ASP.NET Core trace enrichment (the package's own stays) so the span's path tags never carry a
    /// credential. Applied after every other option configuration, whatever registered it.
    /// </summary>
    public static IServiceCollection AddShareLinkTokenTraceRedaction(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services.PostConfigure<AspNetCoreTraceInstrumentationOptions>(options =>
        {
            var inner = options.EnrichWithHttpRequest;
            options.EnrichWithHttpRequest = (activity, request) =>
            {
                inner?.Invoke(activity, request);
                RedactTags(activity);
            };
        });
    }

    /// <summary>Rewrites the path tags of a span.</summary>
    public static void RedactTags(Activity activity)
    {
        ArgumentNullException.ThrowIfNull(activity);
        foreach (string tag in SpanTags)
        {
            if (activity.GetTagItem(tag) is string value && Redact(value) is { } redacted && redacted != value)
            {
                activity.SetTag(tag, redacted);
            }
        }
    }

    // A token is 22 base64url characters; the segment ends at the next slash, a query or the end.
    // Routing is case-insensitive, so the path words are matched that way too.
    [GeneratedRegex(@"(/share-links/)[A-Za-z0-9_-]{22}(?=[/?#]|$)", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 250)]
    private static partial Regex TokenSegment();

    // Any segment after launches/: {launchKey:guid} also accepts the N, braced and parenthesised forms.
    [GeneratedRegex(@"(/(?:public-)?launches/)[^/?#]+", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 250)]
    private static partial Regex LaunchKeySegment();
}

/// <summary>Applies <see cref="ShareLinkTokenRedaction"/> to every string property of a log event, scope properties included.</summary>
public sealed class ShareLinkTokenLogEnricher : ILogEventEnricher
{
    /// <inheritdoc />
    public void Enrich(LogEvent logEvent, ILogEventPropertyFactory propertyFactory)
    {
        ArgumentNullException.ThrowIfNull(logEvent);
        foreach (var property in logEvent.Properties.ToList())
        {
            if (property.Value is ScalarValue { Value: string text } && ShareLinkTokenRedaction.Redact(text) is { } redacted
                && !ReferenceEquals(redacted, text) && redacted != text)
            {
                logEvent.AddOrUpdateProperty(new LogEventProperty(property.Key, new ScalarValue(redacted)));
            }
        }
    }
}
