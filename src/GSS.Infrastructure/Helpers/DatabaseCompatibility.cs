using System.Data.Common;
using System.Globalization;

namespace GSS.Infrastructure.Helpers;

/// <summary>
/// The database compatibility level the data layer needs: 130 (SQL Server 2016) or higher, for <c>OPENJSON</c> (every
/// batch write) and <c>STRING_SPLIT</c> (integer <c>IN</c> lists of <see cref="DapperSettings.InListStringSplitCount"/>
/// or more). Below it both fail with error 208 on every such request, so startup checks it.
/// </summary>
public static class DatabaseCompatibility
{
    /// <summary>The lowest compatibility level the data layer runs on.</summary>
    public const int MinimumLevel = 130;

    /// <summary>Reads the level of the connection's database (any user can read its own database's row).</summary>
    public const string CheckSql = "SELECT CAST(compatibility_level AS int) FROM sys.databases WHERE database_id = DB_ID()";

    /// <summary>The compatibility level of the open connection's database.</summary>
    public static async Task<int> GetLevelAsync(DbConnection connection, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(connection);
        var command = connection.CreateCommand();
        await using (command.ConfigureAwait(false))
        {
            command.CommandText = CheckSql;
            object? value = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
            return Convert.ToInt32(value, CultureInfo.InvariantCulture);
        }
    }

    /// <summary>The statement a DBA runs to raise the level (test the workload first: it changes optimizer behavior).</summary>
    public static string RaiseStatement(string databaseName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        return $"ALTER DATABASE [{databaseName.Replace("]", "]]", StringComparison.Ordinal)}] SET COMPATIBILITY_LEVEL = {MinimumLevel.ToString(CultureInfo.InvariantCulture)};";
    }
}
