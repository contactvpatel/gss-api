using GSS.Core.Entities;
using GSS.Core.Interfaces;

namespace GSS.Business.Helpers;

/// <summary>
/// Whether a share link takes new responses now: its dates and its cap. Answers a person already gave can still be
/// changed whatever the state; the state only stops new responses.
/// </summary>
public static class ShareLinkStates
{
    /// <summary>New responses are accepted.</summary>
    public const string Open = "Open";

    /// <summary>The link's start time has not come yet.</summary>
    public const string NotYetOpen = "NotYetOpen";

    /// <summary>The link's end time has passed.</summary>
    public const string Closed = "Closed";

    /// <summary>The link has as many responses as its cap allows.</summary>
    public const string Full = "Full";

    /// <summary>
    /// The link's state at <paramref name="nowUtc"/> with <paramref name="responseCount"/> responses (read only when
    /// the link has a cap).
    /// </summary>
    public static string Of(SurveyShareLink link, DateTime nowUtc, int responseCount)
    {
        ArgumentNullException.ThrowIfNull(link);
        if (link.OpensAt is { } opensAt && nowUtc < opensAt)
        {
            return NotYetOpen;
        }

        if (link.ClosesAt is { } closesAt && nowUtc >= closesAt)
        {
            return Closed;
        }

        return link.MaxResponses is { } cap && responseCount >= cap ? Full : Open;
    }

    /// <summary>
    /// The link's state at <paramref name="nowUtc"/>, counting its responses only when it has a cap. Inside a Unit of
    /// Work the count reads the transaction's own writes.
    /// </summary>
    public static async Task<string> ReadAsync(
        SurveyShareLink link, ISurveyResponseRepository responses, DateTime nowUtc, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(link);
        ArgumentNullException.ThrowIfNull(responses);
        int count = 0;
        if (link.MaxResponses is not null)
        {
            var counts = await responses.CountByApplicationIdsAsync(link.SurveyId, [link.ApplicationId], cancellationToken)
                .ConfigureAwait(false);
            count = counts.GetValueOrDefault(link.ApplicationId);
        }

        return Of(link, nowUtc, count);
    }

    /// <summary>Why a link in <paramref name="state"/> takes no new response, as told to the respondent.</summary>
    public static string RefusalMessage(string state)
    {
        return state switch
        {
            NotYetOpen => "This survey link is not open yet.",
            Full => "This survey link has reached its response limit.",
            _ => "This survey link is closed."
        };
    }
}
