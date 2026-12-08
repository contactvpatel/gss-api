namespace GSS.Core.Models;

/// <summary>What an export cell holds.</summary>
public enum ExportCellKind
{
    /// <summary>Nothing.</summary>
    Empty,

    /// <summary>Text.</summary>
    Text,

    /// <summary>A number.</summary>
    Number,

    /// <summary>A UTC date and time.</summary>
    DateTime,

    /// <summary>A UTC day, without a time.</summary>
    Date
}

/// <summary>One cell of an exported table: text, a number or a UTC date.</summary>
public readonly record struct ExportCell
{
    private ExportCell(ExportCellKind kind, string? text, decimal number, DateTime date)
    {
        Kind = kind;
        Text = text;
        Number = number;
        Date = date;
    }

    /// <summary>An empty cell.</summary>
    public static ExportCell Empty { get; } = new(ExportCellKind.Empty, null, 0, default);

    /// <summary>What the cell holds.</summary>
    public ExportCellKind Kind { get; }

    /// <summary>The text of a <see cref="ExportCellKind.Text"/> cell.</summary>
    public string? Text { get; }

    /// <summary>The number of a <see cref="ExportCellKind.Number"/> cell.</summary>
    public decimal Number { get; }

    /// <summary>The UTC instant of a <see cref="ExportCellKind.DateTime"/> or <see cref="ExportCellKind.Date"/> cell.</summary>
    public DateTime Date { get; }

    /// <summary>A text cell; empty for null or empty text.</summary>
    public static ExportCell FromText(string? text)
    {
        return string.IsNullOrEmpty(text) ? Empty : new ExportCell(ExportCellKind.Text, text, 0, default);
    }

    /// <summary>A number cell.</summary>
    public static ExportCell FromNumber(decimal number)
    {
        return new ExportCell(ExportCellKind.Number, null, number, default);
    }

    /// <summary>A date and time cell (UTC).</summary>
    public static ExportCell FromDateTime(DateTime utc)
    {
        return new ExportCell(ExportCellKind.DateTime, null, 0, utc);
    }

    /// <summary>A day cell: the UTC day of <paramref name="utc"/>.</summary>
    public static ExportCell FromDate(DateTime utc)
    {
        return new ExportCell(ExportCellKind.Date, null, 0, utc.Date);
    }
}

/// <summary>The file formats of an export.</summary>
public static class ExportFormats
{
    /// <summary>Excel workbook.</summary>
    public const string Xlsx = "xlsx";

    /// <summary>Comma-separated values, UTF-8.</summary>
    public const string Csv = "csv";

    /// <summary>True for a known format (lower case).</summary>
    public static bool IsKnown(string? format)
    {
        return format is Xlsx or Csv;
    }

    /// <summary>The media type of a format's file.</summary>
    public static string ContentType(string format)
    {
        return format switch
        {
            Xlsx => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            Csv => "text/csv; charset=utf-8",
            _ => throw new ArgumentOutOfRangeException(nameof(format), format, "Unknown export format.")
        };
    }
}
