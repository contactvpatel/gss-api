using System.Text;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using GSS.Core.Interfaces.Services;
using GSS.Core.Models;

namespace GSS.Infrastructure.Services.Export;

/// <summary>
/// An Excel workbook with one sheet, <c>Responses</c>, written row by row through <see cref="OpenXmlWriter"/> so the
/// rows are never held as a document. The header row is bold, frozen and filtered; text is inline (no shared strings),
/// numbers are number cells and dates date cells. Characters XML cannot hold are dropped and text is cut to
/// <see cref="TableFileWriterFactory.MaxCellText"/>.
/// </summary>
internal sealed class XlsxTableFileWriter : ITableFileWriter
{
    private const string SheetName = "Responses";

    private const uint HeaderStyle = 1;
    private const uint DateTimeStyle = 2;
    private const uint DateStyle = 3;

    private readonly SpreadsheetDocument _document;
    private readonly WorksheetPart _sheetPart;
    private readonly OpenXmlWriter _writer;
    private readonly int _columns;
    private int _rows;
    private bool _completed;

    public XlsxTableFileWriter(Stream output, IReadOnlyList<string> headers)
    {
        _columns = Math.Max(headers.Count, 1);
        _document = SpreadsheetDocument.Create(output, SpreadsheetDocumentType.Workbook);
        var workbookPart = _document.AddWorkbookPart();
        workbookPart.AddNewPart<WorkbookStylesPart>().Stylesheet = Styles();
        _sheetPart = workbookPart.AddNewPart<WorksheetPart>();
        workbookPart.Workbook = new Workbook(new Sheets(new Sheet
        {
            Id = workbookPart.GetIdOfPart(_sheetPart),
            SheetId = 1,
            Name = SheetName
        }));

        _writer = OpenXmlWriter.Create(_sheetPart);
        _writer.WriteStartElement(new Worksheet());
        _writer.WriteElement(new SheetViews(new SheetView(
            new Pane
            {
                VerticalSplit = 1,
                TopLeftCell = "A2",
                ActivePane = PaneValues.BottomLeft,
                State = PaneStateValues.Frozen
            },
            new Selection { Pane = PaneValues.BottomLeft })
        { TabSelected = true, WorkbookViewId = 0 }));
        _writer.WriteElement(new Columns(
            new Column { Min = 1, Max = 1, Width = 8, CustomWidth = true },
            new Column { Min = 2, Max = (uint)Math.Max(_columns, 2), Width = 24, CustomWidth = true }));
        _writer.WriteStartElement(new SheetData());
        WriteRow([.. headers.Select(ExportCell.FromText)], HeaderStyle);
    }

    public void WriteRow(IReadOnlyList<ExportCell> cells)
    {
        WriteRow(cells, style: null);
    }

    public void Complete()
    {
        if (_completed)
        {
            return;
        }

        _completed = true;
        _writer.WriteEndElement(); // SheetData
        _writer.WriteElement(new AutoFilter { Reference = $"A1:{ColumnName(_columns)}{_rows}" });
        _writer.WriteEndElement(); // Worksheet
        _writer.Close();
        _document.Dispose();
    }

    public void Dispose()
    {
        if (!_completed)
        {
            _writer.Dispose();
            _document.Dispose();
        }
    }

    private void WriteRow(IReadOnlyList<ExportCell> cells, uint? style)
    {
        ArgumentNullException.ThrowIfNull(cells);
        _rows++;
        _writer.WriteStartElement(new Row { RowIndex = (uint)_rows });
        for (int i = 0; i < cells.Count; i++)
        {
            _writer.WriteElement(Cell(cells[i], $"{ColumnName(i + 1)}{_rows}", style));
        }

        _writer.WriteEndElement();
    }

    private static Cell Cell(ExportCell value, string reference, uint? style)
    {
        var cell = new Cell { CellReference = reference };
        switch (value.Kind)
        {
            case ExportCellKind.Text:
                cell.DataType = CellValues.InlineString;
                cell.InlineString = new InlineString(new Text(Clean(value.Text!)) { Space = SpaceProcessingModeValues.Preserve });
                break;
            case ExportCellKind.Number:
                cell.CellValue = new CellValue(value.Number);
                break;
            case ExportCellKind.DateTime:
                cell.CellValue = new CellValue(value.Date.ToOADate());
                cell.StyleIndex = DateTimeStyle;
                break;
            case ExportCellKind.Date:
                cell.CellValue = new CellValue(value.Date.Date.ToOADate());
                cell.StyleIndex = DateStyle;
                break;
        }

        if (style is { } header)
        {
            cell.StyleIndex = header;
        }

        return cell;
    }

    /// <summary>Drops characters XML 1.0 cannot hold (controls other than tab, LF, CR; lone surrogates) and cuts the rest.</summary>
    private static string Clean(string text)
    {
        var clean = new StringBuilder(Math.Min(text.Length, TableFileWriterFactory.MaxCellText));
        for (int i = 0; i < text.Length && clean.Length < TableFileWriterFactory.MaxCellText; i++)
        {
            char c = text[i];
            if (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                if (clean.Length + 2 > TableFileWriterFactory.MaxCellText)
                {
                    break;
                }

                clean.Append(c).Append(text[++i]);
            }
            else if (!char.IsSurrogate(c) && (c >= 0x20 || c is '\t' or '\n' or '\r') && c is not ('￾' or '￿'))
            {
                clean.Append(c);
            }
        }

        return clean.ToString();
    }

    /// <summary>The column letters of a 1-based column number (1 = A, 27 = AA).</summary>
    private static string ColumnName(int column)
    {
        var name = new StringBuilder();
        for (int n = column; n > 0; n = (n - 1) / 26)
        {
            name.Insert(0, (char)('A' + ((n - 1) % 26)));
        }

        return name.ToString();
    }

    private static Stylesheet Styles()
    {
        return new Stylesheet(
            new NumberingFormats(
                new NumberingFormat { NumberFormatId = 164, FormatCode = "yyyy-mm-dd hh:mm" },
                new NumberingFormat { NumberFormatId = 165, FormatCode = "yyyy-mm-dd" })
            { Count = 2 },
            new Fonts(new Font(), new Font(new Bold())) { Count = 2 },
            new Fills(
                new Fill(new PatternFill { PatternType = PatternValues.None }),
                new Fill(new PatternFill { PatternType = PatternValues.Gray125 }))
            { Count = 2 },
            new Borders(new Border()) { Count = 1 },
            new CellStyleFormats(new CellFormat()) { Count = 1 },
            new CellFormats(
                new CellFormat(),
                new CellFormat { FontId = 1, ApplyFont = true },
                new CellFormat { NumberFormatId = 164, ApplyNumberFormat = true },
                new CellFormat { NumberFormatId = 165, ApplyNumberFormat = true })
            { Count = 4 });
    }
}
