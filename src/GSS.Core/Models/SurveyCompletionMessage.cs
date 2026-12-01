namespace GSS.Core.Models;

/// <summary>
/// A completion request owed to a host application (<c>dbo.SurveyCompletionOutbox</c>): written with the answers it
/// reports, delivered after they commit, retried until it is delivered or given up.
/// </summary>
public sealed class SurveyCompletionMessage
{
    /// <summary>Identity column.</summary>
    public int SurveyCompletionOutboxId { get; set; }

    /// <summary>The response the request reports.</summary>
    public int SurveyResponseId { get; set; }

    /// <summary>The host application to tell.</summary>
    public Guid ApplicationId { get; set; }

    /// <summary>The request body, exactly as sent.</summary>
    public string PayloadJson { get; set; } = "{}";

    /// <summary>Deliveries tried so far.</summary>
    public int Attempts { get; set; }

    /// <summary>When the next delivery is due (UTC).</summary>
    public DateTime NextAttemptAt { get; set; }

    /// <summary>When it was delivered (UTC); null while pending.</summary>
    public DateTime? DeliveredAt { get; set; }

    /// <summary>When it was given up (UTC); null while pending.</summary>
    public DateTime? FailedAt { get; set; }

    /// <summary>Why the last delivery failed.</summary>
    public string? LastError { get; set; }

    /// <summary>When it was written (UTC).</summary>
    public DateTime Created { get; set; }
}
