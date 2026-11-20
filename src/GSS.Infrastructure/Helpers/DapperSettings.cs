using System.Data;
using Dapper;

namespace GSS.Infrastructure.Helpers;

/// <summary>
/// Process-wide Dapper settings for SQL Server, applied once before the first query (repository SQL build, the
/// idempotency repository and data-access registration all call <see cref="EnsureConfigured"/>).
/// </summary>
public static class DapperSettings
{
    /// <summary>
    /// Integer lists of at least this many items are sent as one string and split on the server
    /// (<c>IN (SELECT ... FROM STRING_SPLIT(@Ids, ','))</c>, SQL Server 2016+): one parameter and one cached plan for
    /// every list size, instead of <c>IN (@Ids1, ..., @IdsN)</c> with a new plan per size and up to 1000 parameters.
    /// Needs database compatibility level 130 or higher, which startup checks
    /// (<see cref="DatabaseCompatibility"/>).
    /// </summary>
    public const int InListStringSplitCount = 10;

    private static readonly Lock Gate = new();
    private static volatile bool s_configured;

    /// <summary>Applies the settings once; later calls return at once.</summary>
    public static void EnsureConfigured()
    {
        if (s_configured)
        {
            return;
        }

        lock (Gate)
        {
            if (s_configured)
            {
                return;
            }

            // Dapper sends DateTime as legacy datetime (3.33 ms precision) by default: audit stamps lose precision and
            // comparisons with datetime2/datetimeoffset columns convert. datetime2 keeps every tick.
            SqlMapper.AddTypeMap(typeof(DateTime), DbType.DateTime2);
            SqlMapper.AddTypeMap(typeof(DateTime?), DbType.DateTime2);

            SqlMapper.Settings.InListStringSplitCount = InListStringSplitCount;

            // No padding: Dapper pads short lists with NULL parameters, and "x NOT IN (1, 2, NULL)" matches no row, so
            // a padded NOT IN would silently return nothing. Lists under the split threshold cost at most 9 plans.
            SqlMapper.Settings.PadListExpansions = false;

            s_configured = true;
        }
    }
}
