namespace GSS.Business.DTOs;

/// <summary>A background export of a survey's responses.</summary>
public sealed record SurveyExportDto
{
    /// <summary>The export.</summary>
    public int ExportId { get; init; }

    /// <summary>File format: xlsx or csv.</summary>
    public string Format { get; init; } = string.Empty;

    /// <summary>Queued, Running, Ready or Failed.</summary>
    public string Status { get; init; } = string.Empty;

    /// <summary>When it was asked for (UTC).</summary>
    public DateTime RequestedAt { get; init; }

    /// <summary>When it was built, or gave up (UTC); null before.</summary>
    public DateTime? CompletedAt { get; init; }

    /// <summary>The responses in the file; null until it is built.</summary>
    public int? ResponseCount { get; init; }

    /// <summary>The file's name; null until it is built.</summary>
    public string? FileName { get; init; }

    /// <summary>When the export and its file are deleted (UTC).</summary>
    public DateTime ExpiresAt { get; init; }
}

/// <summary>The caller's exports of a survey, and what can be exported.</summary>
public sealed record SurveyExportsDto
{
    /// <summary>The survey's responses now.</summary>
    public int ResponseCount { get; init; }

    /// <summary>The most responses a direct download may hold; above it, prepare the export in the background.</summary>
    public int DownloadNowLimit { get; init; }

    /// <summary>The most responses a background export may hold.</summary>
    public int BackgroundLimit { get; init; }

    /// <summary>The caller's exports of the survey not yet deleted, newest first.</summary>
    public IReadOnlyList<SurveyExportDto> Exports { get; init; } = [];
}

/// <summary>An exported file.</summary>
public sealed record SurveyExportFileDto
{
    /// <summary>The file's name.</summary>
    public string FileName { get; init; } = string.Empty;

    /// <summary>Its media type.</summary>
    public string ContentType { get; init; } = string.Empty;

    /// <summary>Its bytes.</summary>
    public byte[] Content { get; init; } = [];
}

/// <summary>Asks for a background export.</summary>
public sealed record CreateSurveyExportDto
{
    /// <summary>File format: xlsx or csv.</summary>
    public string? Format { get; init; }
}
