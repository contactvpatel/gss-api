using GSS.Core.Models;

namespace GSS.Core.Interfaces.Services;

/// <summary>Writes a table as a file of one of <see cref="ExportFormats"/>.</summary>
public interface ITableFileWriterFactory
{
    /// <summary>Starts a file on <paramref name="output"/> (left open) with its header row.</summary>
    /// <exception cref="ArgumentOutOfRangeException">An unknown format.</exception>
    ITableFileWriter Create(string format, Stream output, IReadOnlyList<string> headers);
}

/// <summary>A table file being written, row by row; <see cref="Complete"/> finishes it.</summary>
public interface ITableFileWriter : IDisposable
{
    /// <summary>Writes one row, its cells in the header's order.</summary>
    void WriteRow(IReadOnlyList<ExportCell> cells);

    /// <summary>Finishes the file. Without it the output is incomplete.</summary>
    void Complete();
}
