using System.Globalization;
using System.Text;
using GSS.Core.Interfaces.Services;
using GSS.Core.Models;

namespace GSS.Infrastructure.Services.Export;

/// <summary>
/// RFC 4180 CSV in UTF-8 with a byte order mark (so Excel reads Gujarati and Hindi), CRLF line ends. Text that Excel
/// would run as a formula (starting <c>=</c>, <c>+</c>, <c>-</c>, <c>@</c>, tab or CR) is written with a leading
/// apostrophe.
/// </summary>
internal sealed class CsvTableFileWriter : ITableFileWriter
{
    private static readonly char[] Quoted = [',', '"', '\r', '\n'];

    private readonly StreamWriter _writer;

    public CsvTableFileWriter(Stream output, IReadOnlyList<string> headers)
    {
        _writer = new StreamWriter(output, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true), bufferSize: 64 * 1024, leaveOpen: true)
        {
            NewLine = "\r\n"
        };
        WriteRow([.. headers.Select(ExportCell.FromText)]);
    }

    public void WriteRow(IReadOnlyList<ExportCell> cells)
    {
        ArgumentNullException.ThrowIfNull(cells);
        for (int i = 0; i < cells.Count; i++)
        {
            if (i > 0)
            {
                _writer.Write(',');
            }

            _writer.Write(Field(cells[i]));
        }

        _writer.WriteLine();
    }

    public void Complete()
    {
        _writer.Flush();
    }

    public void Dispose()
    {
        _writer.Dispose();
    }

    private static string Field(ExportCell cell)
    {
        string text = cell.Kind switch
        {
            ExportCellKind.Text => Guard(cell.Text!),
            ExportCellKind.Number => cell.Number.ToString(CultureInfo.InvariantCulture),
            ExportCellKind.DateTime => cell.Date.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
            ExportCellKind.Date => cell.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            _ => string.Empty
        };
        return text.IndexOfAny(Quoted) >= 0
            ? "\"" + text.Replace("\"", "\"\"", StringComparison.Ordinal) + "\""
            : text;
    }

    private static string Guard(string text)
    {
        return text[0] is '=' or '+' or '-' or '@' or '\t' or '\r' ? "'" + text : text;
    }
}
