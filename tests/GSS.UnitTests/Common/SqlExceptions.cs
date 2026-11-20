using System.Reflection;
using Microsoft.Data.SqlClient;

namespace GSS.UnitTests.Common;

/// <summary>
/// Real <see cref="SqlException"/>s for unit tests. SqlClient has no public constructor, so this uses its internal
/// factory; a SqlClient upgrade that changes it fails these helpers loudly instead of silently testing a fake.
/// </summary>
public static class SqlExceptions
{
    private const BindingFlags Internal = BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

    /// <summary>A SqlException with one error of <paramref name="number"/> and <paramref name="severity"/>.</summary>
    public static SqlException Create(int number, byte severity = 16, string message = "fake SQL Server error")
    {
        return Create([(number, severity)], message);
    }

    /// <summary>A SqlException with the errors in order (the first is <see cref="SqlException.Number"/>).</summary>
    public static SqlException Create(IReadOnlyList<(int Number, byte Severity)> errors, string message = "fake SQL Server error")
    {
        var collection = (SqlErrorCollection)(typeof(SqlErrorCollection).GetConstructor(Internal, Type.EmptyTypes)
            ?? throw MissingInternal("SqlErrorCollection()")).Invoke(null);
        var add = typeof(SqlErrorCollection).GetMethod("Add", Internal, [typeof(SqlError)])
            ?? throw MissingInternal("SqlErrorCollection.Add(SqlError)");
        var errorConstructor = typeof(SqlError).GetConstructor(
            Internal,
            [typeof(int), typeof(byte), typeof(byte), typeof(string), typeof(string), typeof(string), typeof(int), typeof(Exception)])
            ?? throw MissingInternal("SqlError(int, byte, byte, string, string, string, int, Exception)");

        foreach ((int number, byte severity) in errors)
        {
            object error = errorConstructor.Invoke([number, (byte)1, severity, "fake-server", message, "", 0, null]);
            add.Invoke(collection, [error]);
        }

        var create = typeof(SqlException).GetMethod("CreateException", Internal, [typeof(SqlErrorCollection), typeof(string)])
            ?? throw MissingInternal("SqlException.CreateException(SqlErrorCollection, string)");
        return (SqlException)create.Invoke(null, [collection, "16.00.0000"])!;
    }

    private static InvalidOperationException MissingInternal(string member)
    {
        return new InvalidOperationException($"Microsoft.Data.SqlClient no longer has the internal {member}; update SqlExceptions.");
    }
}
