using System.Text;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using FluentAssertions;
using GSS.Core.Models;
using GSS.Infrastructure.Services.Export;
using GSS.UnitTests.Common;
using Xunit;

namespace GSS.UnitTests.Infrastructure.Services.Export;

/// <summary>The CSV and Excel writers of response exports, read back.</summary>
[Trait("Category", TestCategories.Unit)]
public class TableFileWriterTests
{
    private static readonly DateTime Saved = new(2026, 12, 7, 14, 30, 15, DateTimeKind.Utc);

    private readonly TableFileWriterFactory _factory = new();

    [Fact]
    public void Csv_StartsWithBom_QuotesAndEndsLinesWithCrLf()
    {
        byte[] bytes = Write(ExportFormats.Csv, ["#", "Comments"],
            [ExportCell.FromNumber(1), ExportCell.FromText("Big, \"warm\"\nhall")],
            [ExportCell.FromNumber(2.5m), ExportCell.Empty]);

        bytes.Take(3).Should().Equal(0xEF, 0xBB, 0xBF);
        Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3).Should().Be(
            "#,Comments\r\n1,\"Big, \"\"warm\"\"\nhall\"\r\n2.5,\r\n");
    }

    [Theory]
    [InlineData("=SUM(A1)", "'=SUM(A1)")]
    [InlineData("+91 98", "'+91 98")]
    [InlineData("-x", "'-x")]
    [InlineData("@cmd", "'@cmd")]
    [InlineData("\tx", "'\tx")]
    [InlineData("plain", "plain")]
    public void Csv_TextThatExcelWouldRun_GetsAQuote(string text, string written)
    {
        Csv([ExportCell.FromText(text)]).Should().Be("A\r\n" + written + "\r\n");
    }

    [Fact]
    public void Csv_NegativeNumber_IsWrittenAsANumber()
    {
        Csv([ExportCell.FromNumber(-12.5m)]).Should().Be("A\r\n-12.5\r\n");
    }

    [Fact]
    public void Csv_Dates_AreInvariant_AndTheDayOnlyWhenAsked()
    {
        Csv([ExportCell.FromDateTime(Saved)]).Should().Be("A\r\n2026-12-07 14:30:15\r\n");
        Csv([ExportCell.FromDate(Saved)]).Should().Be("A\r\n2026-12-07\r\n");
    }

    [Fact]
    public void Csv_Gujarati_RoundTrips()
    {
        Csv([ExportCell.FromText("સભા")]).Should().Be("A\r\nસભા\r\n");
    }

    [Fact]
    public void Xlsx_HasOneSheet_WithTheHeaderAndTypedCells()
    {
        byte[] bytes = Write(ExportFormats.Xlsx, ["#", "Comments", "Amount", "Submitted"],
            [ExportCell.FromNumber(1), ExportCell.FromText("  Big hall "), ExportCell.FromNumber(1234.5m), ExportCell.FromDateTime(Saved)],
            [ExportCell.FromNumber(2), ExportCell.Empty, ExportCell.FromText("12abc"), ExportCell.FromDate(Saved)]);

        using var document = SpreadsheetDocument.Open(new MemoryStream(bytes), false);
        var workbook = document.WorkbookPart!;
        workbook.Workbook!.Sheets!.Elements<Sheet>().Select(s => s.Name!.Value).Should().Equal("Responses");
        var rows = Rows(document);
        rows.Should().HaveCount(3);
        rows[0].Select(c => c.Text).Should().Equal("#", "Comments", "Amount", "Submitted");
        rows[1].Select(c => c.Text).Should().Equal("1", "  Big hall ", "1234.5", Saved.ToOADate().ToString(System.Globalization.CultureInfo.InvariantCulture));
        rows[1][1].Type.Should().Be(CellValues.InlineString);
        rows[1][2].Type.Should().BeNull("a number cell has no type");
        rows[2].Select(c => c.Text).Should().Equal("2", "", "12abc", Saved.Date.ToOADate().ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public void Xlsx_FreezesAndFiltersTheHeader_AndFormatsDates()
    {
        byte[] bytes = Write(ExportFormats.Xlsx, ["A", "B"],
            [ExportCell.FromDateTime(Saved), ExportCell.FromDate(Saved)]);

        using var document = SpreadsheetDocument.Open(new MemoryStream(bytes), false);
        var sheet = document.WorkbookPart!.WorksheetParts.Single().Worksheet!;
        var pane = sheet.SheetViews!.Elements<SheetView>().Single().Pane!;
        pane.State!.Value.Should().Be(PaneStateValues.Frozen);
        pane.TopLeftCell!.Value.Should().Be("A2");
        sheet.Elements<AutoFilter>().Single().Reference!.Value.Should().Be("A1:B2");

        var formats = document.WorkbookPart.WorkbookStylesPart!.Stylesheet!.NumberingFormats!.Elements<NumberingFormat>()
            .ToDictionary(f => f.NumberFormatId!.Value, f => f.FormatCode!.Value);
        var styles = document.WorkbookPart.WorkbookStylesPart.Stylesheet!.CellFormats!.Elements<CellFormat>().ToList();
        var cells = sheet.Descendants<Row>().ElementAt(1).Elements<Cell>().ToList();
        formats[styles[(int)cells[0].StyleIndex!.Value].NumberFormatId!.Value].Should().Be("yyyy-mm-dd hh:mm");
        formats[styles[(int)cells[1].StyleIndex!.Value].NumberFormatId!.Value].Should().Be("yyyy-mm-dd");
        var header = sheet.Descendants<Row>().First().Elements<Cell>().First();
        styles[(int)header.StyleIndex!.Value].FontId!.Value.Should().NotBe(0u, "the header is bold");
    }

    [Fact]
    public void Xlsx_PassesTheOpenXmlValidator()
    {
        byte[] bytes = Write(ExportFormats.Xlsx, ["#", "Name", "Submitted", "Day"],
            [ExportCell.FromNumber(1), ExportCell.FromText("Atma"), ExportCell.FromDateTime(Saved), ExportCell.FromDate(Saved)],
            [ExportCell.FromNumber(2), ExportCell.Empty, ExportCell.Empty, ExportCell.Empty]);

        using var document = SpreadsheetDocument.Open(new MemoryStream(bytes), false);
        new DocumentFormat.OpenXml.Validation.OpenXmlValidator().Validate(document).Select(e => e.Description).Should().BeEmpty();
    }

    [Fact]
    public void Xlsx_DropsCharactersXmlCannotHold_AndCutsTextToTheCellLimit()
    {
        byte[] bytes = Write(ExportFormats.Xlsx, ["A", "B"],
            [ExportCell.FromText("a\u0001b\u000Bc"), ExportCell.FromText(new string('x', 40_000))]);

        using var document = SpreadsheetDocument.Open(new MemoryStream(bytes), false);
        var row = Rows(document)[1];
        row[0].Text.Should().Be("abc");
        row[1].Text.Should().HaveLength(TableFileWriterFactory.MaxCellText);
    }

    [Fact]
    public void UnknownFormat_Throws()
    {
        var act = () => _factory.Create("pdf", new MemoryStream(), ["A"]);

        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    private string Csv(IReadOnlyList<ExportCell> row)
    {
        byte[] bytes = Write(ExportFormats.Csv, ["A"], row);
        return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
    }

    private byte[] Write(string format, IReadOnlyList<string> headers, params IReadOnlyList<ExportCell>[] rows)
    {
        using var output = new MemoryStream();
        using (var writer = _factory.Create(format, output, headers))
        {
            foreach (var row in rows)
            {
                writer.WriteRow(row);
            }

            writer.Complete();
        }

        return output.ToArray();
    }

    private static List<List<(string Text, CellValues? Type)>> Rows(SpreadsheetDocument document)
    {
        var sheet = document.WorkbookPart!.WorksheetParts.Single().Worksheet!;
        return
        [
            .. sheet.Descendants<Row>().Select(row => row.Elements<Cell>()
                .Select(cell => (cell.InlineString?.InnerText ?? cell.CellValue?.Text ?? string.Empty, cell.DataType?.Value))
                .ToList())
        ];
    }
}
