namespace GSS.Api.Models;

/// <summary>The file a response export downloads.</summary>
public class SurveyExportQuery
{
    /// <summary>File format: xlsx (Excel) or csv.</summary>
    public string? Format { get; set; }
}
