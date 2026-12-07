using System.Globalization;
using System.Reflection;
using System.Text;
using FluentAssertions;
using GSS.Business.Helpers;
using GSS.Infrastructure.DbUp.Core;
using GSS.IntegrationTests.Fixtures;
using Microsoft.Data.SqlClient;
using Xunit;

namespace GSS.IntegrationTests.Persistence;

/// <summary>
/// The formatted question types: their seed (GSS-018) and the report text of their structured answers (GSS-017, read through GetResponseValue);
/// and the rename of "Reorder Response Options" to "Ranking" (GSS-020).
/// </summary>
[Collection("IntegrationDatabase")]
[Trait("Category", TestCategories.Integration)]
public class QuestionTypeIntegrationTests(TestDatabaseFixture fixture, WebAppFactory factory)
{
    private const string Seeds = "GSS.Infrastructure.DbUp.Seeds.Development.";

    [Fact]
    public async Task Seed_AddsEachTypeAfterTheReferenceData_AndIsRepeatable()
    {
        _ = factory.Server;
        await fixture.ResetDatabaseAsync();

        await using SqlConnection connection = new(TestDatabaseSettings.ConnectionString("gss-question-type-test"));
        await connection.OpenAsync();
        await using SqlTransaction transaction = (SqlTransaction)await connection.BeginTransactionAsync();
        try
        {
            await ExecuteAsync(connection, transaction, ReadSeed("20261121-110000-GSS-005-Survey-Reference-Data.sql"));
            string seed = ReadSeed("20261206-150200-GSS-018-Question-Types.sql");

            await ExecuteAsync(connection, transaction, seed);
            await ExecuteAsync(connection, transaction, seed);

            foreach (string name in QuestionTypeNames.Formatted)
            {
                (await ScalarAsync(connection, transaction, $"""
                    SELECT COUNT(*) FROM [dbo].[Code] c JOIN [dbo].[CodeGroup] g ON g.[CodeGroupId] = c.[CodeGroupId]
                    WHERE g.[Name] = 'QuestionTypeId' AND c.[Name] = '{name}' AND c.[IsDeleted] = 0 AND c.[CodeId] > 66
                    """)).Should().Be("1", name);
            }

            (await ScalarAsync(connection, transaction, "SELECT COUNT(*) FROM [dbo].[Code]"))
                .Should().Be((66 + QuestionTypeNames.Formatted.Count).ToString(CultureInfo.InvariantCulture));
        }
        finally
        {
            await transaction.RollbackAsync();
        }
    }

    [Fact]
    public async Task RankingSeed_RenamesTheTypeTheReferenceDataAdds_KeepingItsId_AndIsRepeatable()
    {
        _ = factory.Server;
        await fixture.ResetDatabaseAsync();

        await using SqlConnection connection = new(TestDatabaseSettings.ConnectionString("gss-question-type-test"));
        await connection.OpenAsync();
        await using SqlTransaction transaction = (SqlTransaction)await connection.BeginTransactionAsync();
        try
        {
            await ExecuteAsync(connection, transaction, ReadSeed("20261121-110000-GSS-005-Survey-Reference-Data.sql"));
            string seed = ReadSeed("20261207-100100-GSS-020-Ranking-Question-Type.sql");

            await ExecuteAsync(connection, transaction, seed);
            await ExecuteAsync(connection, transaction, seed);

            (await ScalarAsync(connection, transaction, "SELECT [Name] FROM [dbo].[Code] WHERE [CodeId] = 60"))
                .Should().Be(QuestionTypeNames.Ranking);
            (await ScalarAsync(connection, transaction, "SELECT COUNT(*) FROM [dbo].[Code] WHERE [Name] = 'Reorder Response Options'"))
                .Should().Be("0");
            (await ScalarAsync(connection, transaction, "SELECT COUNT(*) FROM [dbo].[Code]")).Should().Be("66");
        }
        finally
        {
            await transaction.RollbackAsync();
        }
    }

    [Theory]
    [InlineData(QuestionTypeNames.Signature, "data:image/png;base64,iVBORw0KGgo=", "Signed")]
    [InlineData(QuestionTypeNames.Currency, "1200.50", "1200.50")]
    public async Task Reports_ReadASignatureAsSigned_AndOtherAnswersAsStored(string type, string value, string expected)
    {
        _ = factory.Server;
        await fixture.ResetDatabaseAsync();

        await using SqlConnection connection = new(TestDatabaseSettings.ConnectionString("gss-question-type-test"));
        await connection.OpenAsync();
        await using SqlTransaction transaction = (SqlTransaction)await connection.BeginTransactionAsync();
        try
        {
            string code = await ScalarAsync(connection, transaction, $"""
                INSERT INTO [dbo].[CodeGroup] ([Name], [IsDeleted], [CreatedBy], [LastUpdatedBy]) VALUES ('QuestionTypeId', 0, 1, 1);
                INSERT INTO [dbo].[Code] ([Name], [CodeGroupId], [DisplayOrder], [IsDeleted], [CreatedBy], [LastUpdatedBy])
                VALUES ('{type}', SCOPE_IDENTITY(), 1, 0, 1, 1);
                SELECT CAST(SCOPE_IDENTITY() AS int);
                """);

            await using SqlCommand function = new(
                "SELECT [dbo].[GetResponseValue](1, @Type, NULL, NULL, @Value)", connection, transaction);
            function.Parameters.AddWithValue("@Type", int.Parse(code, CultureInfo.InvariantCulture));
            function.Parameters.AddWithValue("@Value", value);
            (await function.ExecuteScalarAsync()).Should().Be(expected);
        }
        finally
        {
            await transaction.RollbackAsync();
        }
    }

    private static string ReadSeed(string name)
    {
        Assembly assembly = typeof(DatabaseMigrationInitFilter).Assembly;
        using Stream stream = assembly.GetManifestResourceStream(Seeds + name)
            ?? throw new InvalidOperationException($"Embedded seed '{name}' was not found.");
        using StreamReader reader = new(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return reader.ReadToEnd();
    }

    private static async Task ExecuteAsync(SqlConnection connection, SqlTransaction transaction, string sql)
    {
        await using SqlCommand command = new(sql, connection, transaction) { CommandTimeout = 300 };
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<string> ScalarAsync(SqlConnection connection, SqlTransaction transaction, string sql)
    {
        await using SqlCommand command = new(sql, connection, transaction);
        return Convert.ToString(await command.ExecuteScalarAsync(), CultureInfo.InvariantCulture)!;
    }
}
