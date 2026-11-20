using Dapper;
using FluentAssertions;
using GSS.Infrastructure.Helpers;
using GSS.IntegrationTests.Fixtures;
using Microsoft.Data.SqlClient;
using Xunit;

namespace GSS.IntegrationTests.Persistence;

/// <summary>Dapper's SQL Server settings (<see cref="DapperSettings"/>) on a real server.</summary>
[Collection("IntegrationDatabase")]
[Trait("Category", TestCategories.Integration)]
public class DapperSettingsIntegrationTests
{
    public DapperSettingsIntegrationTests()
    {
        DapperSettings.EnsureConfigured();
    }

    [Fact]
    public async Task DateTimeParameter_KeepsEveryTick()
    {
        // Legacy datetime would round this to 2026-11-21 10:15:30.123.
        DateTime value = new DateTime(2026, 11, 21, 10, 15, 30, DateTimeKind.Utc).AddTicks(1234567);
        await using SqlConnection connection = new(TestDatabaseSettings.ConnectionString());

        DateTime roundTripped = await connection.QuerySingleAsync<DateTime>("SELECT CAST(@Value AS datetime2(7))", new { Value = value });

        roundTripped.Ticks.Should().Be(value.Ticks);
    }

    [Fact]
    public async Task IntegerInList_OfAnySizeFromTheThreshold_SharesOneCachedPlan()
    {
        // A marker unique to this run finds only this test's statements in the plan cache.
        string marker = $"in_list_{Guid.NewGuid():N}";
        string sql = $"SELECT COUNT(*) /* {marker} */ FROM sys.all_objects WHERE [object_id] IN @Ids";
        await using SqlConnection connection = new(TestDatabaseSettings.ConnectionString());

        foreach (int size in new[] { DapperSettings.InListStringSplitCount, 25, 333, 1000 })
        {
            await connection.ExecuteScalarAsync<int>(sql, new { Ids = Enumerable.Range(1, size).ToArray() });
        }

        int statements = await connection.QuerySingleAsync<int>(
            """
            SELECT COUNT(*) FROM sys.dm_exec_cached_plans AS p
            CROSS APPLY sys.dm_exec_sql_text(p.plan_handle) AS t
            WHERE t.text LIKE @Pattern AND t.text NOT LIKE '%dm_exec_cached_plans%'
            """,
            new { Pattern = $"%{marker}%" });
        statements.Should().Be(1, "every list size is one string parameter split on the server, not one parameter per id");
    }

    /// <summary>
    /// Short lists are not padded: Dapper pads with NULLs, and NOT IN with a NULL matches nothing, so a padded short
    /// NOT IN list would silently return no rows.
    /// </summary>
    [Fact]
    public async Task ShortNotInList_ReturnsTheRowsOutsideIt()
    {
        await using SqlConnection connection = new(TestDatabaseSettings.ConnectionString());

        int outside = await connection.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM (VALUES (1), (2), (3), (4), (5), (6), (7)) AS v(x) WHERE x NOT IN @Ids", new { Ids = new[] { 1, 2 } });

        outside.Should().Be(5);
    }

    [Fact]
    public async Task IntegerInList_OfAThousandIds_RunsAsOneParameter()
    {
        int[] ids = [.. Enumerable.Range(1, 1000)];
        await using SqlConnection connection = new(TestDatabaseSettings.ConnectionString());

        int matched = await connection.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM (SELECT TOP (2000) ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) AS n FROM sys.all_objects a CROSS JOIN sys.all_objects b) AS t WHERE n IN @Ids",
            new { Ids = ids });

        matched.Should().Be(1000);
    }
}
