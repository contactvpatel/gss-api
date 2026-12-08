using GSS.Core.Interfaces.Services;
using GSS.Core.Models;

namespace GSS.Infrastructure.Services.Export;

/// <summary><see cref="ITableFileWriterFactory"/> for CSV and Excel.</summary>
public sealed class TableFileWriterFactory : ITableFileWriterFactory
{
    /// <summary>The most characters an Excel cell holds; longer text is cut to it.</summary>
    public const int MaxCellText = 32_767;

    /// <inheritdoc />
    public ITableFileWriter Create(string format, Stream output, IReadOnlyList<string> headers)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(headers);
        return format switch
        {
            ExportFormats.Csv => new CsvTableFileWriter(output, headers),
            ExportFormats.Xlsx => new XlsxTableFileWriter(output, headers),
            _ => throw new ArgumentOutOfRangeException(nameof(format), format, "Unknown export format.")
        };
    }
}
