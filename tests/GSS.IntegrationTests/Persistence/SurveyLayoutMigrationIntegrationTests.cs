using Dapper;
using FluentAssertions;
using GSS.IntegrationTests.Fixtures;
using Microsoft.Data.SqlClient;
using Xunit;

namespace GSS.IntegrationTests.Persistence;

/// <summary>Migration GSS-006: the column that puts survey questions side by side.</summary>
[Collection("IntegrationDatabase")]
[Trait("Category", TestCategories.Integration)]
public class SurveyLayoutMigrationIntegrationTests(WebAppFactory factory)
{
    [Fact]
    public async Task SurveyTemplate_HasANullableIntLayoutRow()
    {
        _ = factory.Server; // starts the host, so the migrations have run
        await using SqlConnection connection = new(TestDatabaseSettings.ConnectionString());

        var column = await connection.QuerySingleOrDefaultAsync<(string Type, bool IsNullable)>(
            """
            SELECT TYPE_NAME(system_type_id), is_nullable FROM sys.columns
            WHERE object_id = OBJECT_ID(N'[dbo].[SurveyTemplate]') AND name = N'LayoutRow'
            """);

        column.Should().Be(("int", true));
    }
}
