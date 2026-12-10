namespace GSS.Core.Models;

/// <summary>The states of a background export (<c>dbo.SurveyResponseExport.Status</c>).</summary>
public static class SurveyResponseExportStatus
{
    /// <summary>Waiting to be built, or to be tried again.</summary>
    public const string Queued = "Queued";

    /// <summary>Being built by a pod, until its lease (<c>NextAttemptAt</c>) runs out.</summary>
    public const string Running = "Running";

    /// <summary>Built; the file can be downloaded until it expires.</summary>
    public const string Ready = "Ready";

    /// <summary>Not built after every attempt.</summary>
    public const string Failed = "Failed";
}

/// <summary>A background export of a survey's responses, without its file.</summary>
public sealed class SurveyResponseExportRecord
{
    /// <summary>The export.</summary>
    public int SurveyResponseExportId { get; set; }

    /// <summary>The survey exported.</summary>
    public int SurveyId { get; set; }

    /// <summary>The file format (<see cref="ExportFormats"/>).</summary>
    public string Format { get; set; } = string.Empty;

    /// <summary>Its state (<see cref="SurveyResponseExportStatus"/>).</summary>
    public string Status { get; set; } = string.Empty;

    /// <summary>The MIS person who asked for it; only they see it.</summary>
    public int RequestedBy { get; set; }

    /// <summary>When it was asked for (UTC).</summary>
    public DateTime RequestedAt { get; set; }

    /// <summary>How many times building it started.</summary>
    public int Attempts { get; set; }

    /// <summary>When it is due (queued), or when the lease of the pod building it runs out (running), UTC.</summary>
    public DateTime NextAttemptAt { get; set; }

    /// <summary>When it was built or gave up (UTC).</summary>
    public DateTime? CompletedAt { get; set; }

    /// <summary>The responses in the file, once built.</summary>
    public int? ResponseCount { get; set; }

    /// <summary>The file's name, once built.</summary>
    public string? FileName { get; set; }

    /// <summary>Why the last attempt failed.</summary>
    public string? LastError { get; set; }

    /// <summary>When it and its file are deleted (UTC).</summary>
    public DateTime ExpiresAt { get; set; }
}

/// <summary>An exported file.</summary>
/// <param name="FileName">The file's name.</param>
/// <param name="Format">Its format (<see cref="ExportFormats"/>).</param>
/// <param name="Content">Its bytes.</param>
public sealed record SurveyResponseExportFile(string FileName, string Format, byte[] Content);
