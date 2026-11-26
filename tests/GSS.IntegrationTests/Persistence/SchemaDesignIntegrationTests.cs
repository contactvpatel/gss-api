using FluentAssertions;
using GSS.IntegrationTests.Fixtures;
using Microsoft.Data.SqlClient;
using Xunit;

namespace GSS.IntegrationTests.Persistence;

/// <summary>
/// The indexing standard's checkable rules (.docs/standards/database-indexing-guidelines.md), on every dbo table the
/// migrations create. Test-only tables are named *_probe and excluded. The survey schema copied from production
/// (migration GSS-002) is shared with the legacy app and keeps its known breaches, listed here one by one: never add
/// to these lists for a new object, and remove an entry when a migration fixes it.
/// </summary>
[Collection("IntegrationDatabase")]
[Trait("Category", TestCategories.Integration)]
public class SchemaDesignIntegrationTests(WebAppFactory factory)
{
    private const string ServiceTables = """
        SELECT t.object_id, t.name FROM sys.tables AS t
        WHERE t.schema_id = SCHEMA_ID('dbo') AND t.name NOT LIKE '%[_]probe' AND t.name <> 'SchemaVersions'
        """;

    /// <summary>Foreign keys of the copied schema that no index leads.</summary>
    private static readonly string[] LegacyUnindexedForeignKeys =
    [
        "FK_SurveyAssignment_Survey",
        "FK_SurveyAssignmentOwner_SurveyAssignment",
        "FK_SurveyEntity_Survey",
        "FK_SurveyOccurrence_SurveyAssignment",
        "FK_SurveyOwner_Survey",
        "FK_SurveyResponse_SurveyOccurrence",
        "FK_SurveySchedule_Survey"
    ];

    /// <summary>Tables of the copied schema whose audit columns are <c>datetime</c>.</summary>
    private static readonly string[] LegacyDatetimeTables =
    [
        "Code", "CodeGroup", "MisEntity", "Question", "QuestionResponse", "RegularExpression", "Response", "Section",
        "Survey", "SurveyAssignment", "SurveyAssignmentOwner", "SurveyEntity", "SurveyFieldRule", "SurveyFieldRuleAction",
        "SurveyFieldRuleCondition", "SurveyOccurrence", "SurveyOwner", "SurveyResponse", "SurveyResponseAnswer",
        "SurveySchedule", "SurveySubType", "SurveyTemplate", "SurveyTemplateRegularExpression", "SurveyType"
    ];

    /// <summary>The copied schema's <c>datetime</c> columns, as <c>Table.Column</c>.</summary>
    private static readonly string[] LegacyDatetimeColumns =
    [
        .. LegacyDatetimeTables.SelectMany(table => new[] { $"{table}.Created", $"{table}.LastUpdated" }),
        "SurveyOccurrence.SurveySubmittedDate"
    ];

    [Fact]
    public async Task EveryTable_HasAClusteredIndex()
    {
        var heaps = await NamesAsync($"""
            WITH service AS ({ServiceTables})
            SELECT s.name FROM service AS s
            WHERE NOT EXISTS (SELECT 1 FROM sys.indexes AS i WHERE i.object_id = s.object_id AND i.type = 1)
            """);

        heaps.Should().BeEmpty("a heap has no clustered key to seek, page through or append to");
    }

    [Fact]
    public async Task EveryForeignKey_LeadsAnIndex()
    {
        var unindexed = await NamesAsync($"""
            WITH service AS ({ServiceTables})
            SELECT fk.name FROM sys.foreign_keys AS fk
            JOIN service AS s ON s.object_id = fk.parent_object_id
            WHERE NOT EXISTS (
                SELECT 1 FROM sys.indexes AS i
                WHERE i.object_id = fk.parent_object_id
                  AND NOT EXISTS (
                      SELECT 1 FROM sys.foreign_key_columns AS fkc
                      WHERE fkc.constraint_object_id = fk.object_id
                        AND NOT EXISTS (
                            SELECT 1 FROM sys.index_columns AS ic
                            WHERE ic.object_id = i.object_id AND ic.index_id = i.index_id
                              AND ic.column_id = fkc.parent_column_id AND ic.key_ordinal = fkc.constraint_column_id)))
            """);

        unindexed.Except(LegacyUnindexedForeignKeys)
            .Should().BeEmpty("deleting a parent row, and every existence check, scans an unindexed child table");
    }

    [Fact]
    public async Task NoColumn_UsesTheLegacyDatetimeTypes()
    {
        var columns = await NamesAsync($"""
            WITH service AS ({ServiceTables})
            SELECT CONCAT(s.name, '.', c.name) FROM service AS s
            JOIN sys.columns AS c ON c.object_id = s.object_id
            WHERE TYPE_NAME(c.system_type_id) IN ('datetime', 'smalldatetime')
            """);

        columns.Except(LegacyDatetimeColumns)
            .Should().BeEmpty("Dapper sends DateTime as datetime2, which would convert a datetime column and scan its index");
    }

    private async Task<IReadOnlyList<string>> NamesAsync(string sql)
    {
        _ = factory.Server; // starts the host, so the migrations have run
        await using SqlConnection connection = new(TestDatabaseSettings.ConnectionString());
        await connection.OpenAsync();
        await using SqlCommand command = new(sql, connection);
        await using var reader = await command.ExecuteReaderAsync();
        List<string> names = [];
        while (await reader.ReadAsync())
        {
            names.Add(reader.GetString(0));
        }

        return names;
    }
}
