using System.Globalization;
using System.Reflection;
using System.Text;
using FluentAssertions;
using GSS.Infrastructure.DbUp.Core;
using GSS.IntegrationTests.Fixtures;
using Microsoft.Data.SqlClient;
using Xunit;

namespace GSS.IntegrationTests.Persistence;

/// <summary>Executes the real Development seed; the other environment resources are byte-identical by architecture test.</summary>
[Collection("IntegrationDatabase")]
[Trait("Category", TestCategories.Integration)]
public class SeedScriptIntegrationTests(TestDatabaseFixture fixture, WebAppFactory factory)
{
    private const string ResourceName =
        "GSS.Infrastructure.DbUp.Seeds.Development.20261121-110000-GSS-005-Survey-Reference-Data.sql";

    [Fact]
    public async Task Seed_InsertsMissingRows_PreservesExistingRows_AndIsRepeatable()
    {
        _ = factory.Server;
        await fixture.ResetDatabaseAsync();
        string script = ReadSeed();

        await using SqlConnection connection = new(TestDatabaseSettings.ConnectionString("gss-seed-test"));
        await connection.OpenAsync();
        await using SqlTransaction transaction = (SqlTransaction)await connection.BeginTransactionAsync();
        try
        {
            await ExecuteAsync(connection, transaction, """
                SET IDENTITY_INSERT [dbo].[CodeGroup] ON;
                INSERT INTO [dbo].[CodeGroup]
                    ([CodeGroupId], [Name], [IsDeleted], [Created], [CreatedBy], [LastUpdated], [LastUpdatedBy])
                VALUES
                    (1, 'existing sentinel', 0, '2026-01-01', 1, '2026-01-01', 1);
                SET IDENTITY_INSERT [dbo].[CodeGroup] OFF;
                """);

            await ExecuteAsync(connection, transaction, script);
            await AssertSeededAsync(connection, transaction);

            await ExecuteAsync(connection, transaction, script);
            await AssertSeededAsync(connection, transaction);
        }
        finally
        {
            await transaction.RollbackAsync();
        }
    }

    private static async Task AssertSeededAsync(SqlConnection connection, SqlTransaction transaction)
    {
        (await ScalarInt64Async(connection, transaction, "SELECT COUNT(*) FROM [dbo].[CodeGroup]")).Should().Be(16);
        (await ScalarInt64Async(connection, transaction, "SELECT COUNT(*) FROM [dbo].[Code]")).Should().Be(66);
        (await ScalarInt64Async(connection, transaction, "SELECT COUNT(*) FROM [dbo].[MisEntity]")).Should().Be(2632);
        (await ScalarInt64Async(connection, transaction, "SELECT COUNT(*) FROM [dbo].[RegularExpression]")).Should().Be(5);

        (await ScalarStringAsync(connection, transaction,
            "SELECT [Name] FROM [dbo].[CodeGroup] WHERE [CodeGroupId] = 1")).Should().Be("existing sentinel");
        (await ScalarStringAsync(connection, transaction,
            "SELECT [Name] FROM [dbo].[Code] WHERE [CodeId] = 45")).Should().Be("Text Area (Multiline Text Box)");
        (await ScalarStringAsync(connection, transaction,
            "SELECT [HierarchyId] FROM [dbo].[MisEntity] WHERE [EntityId] = 12890")).Should().BeEmpty();
        (await ScalarAsync(connection, transaction,
            "SELECT [AddressId] FROM [dbo].[MisEntity] WHERE [EntityId] = 1")).Should().Be(DBNull.Value);
        (await ScalarStringAsync(connection, transaction,
            "SELECT [Pattern] FROM [dbo].[RegularExpression] WHERE [RegularExpressionId] = 1")).Should().Be(@"^\d+$");

        (await ScalarInt64Async(connection, transaction, "SELECT CONVERT(bigint, IDENT_CURRENT('[dbo].[CodeGroup]'))")).Should().Be(16);
        (await ScalarInt64Async(connection, transaction, "SELECT CONVERT(bigint, IDENT_CURRENT('[dbo].[Code]'))")).Should().Be(66);
        (await ScalarInt64Async(connection, transaction, "SELECT CONVERT(bigint, IDENT_CURRENT('[dbo].[MisEntity]'))")).Should().Be(12895);
        (await ScalarInt64Async(connection, transaction, "SELECT CONVERT(bigint, IDENT_CURRENT('[dbo].[RegularExpression]'))")).Should().Be(5);
    }

    private static string ReadSeed()
    {
        Assembly assembly = typeof(DatabaseMigrationInitFilter).Assembly;
        using Stream stream = assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"Embedded seed '{ResourceName}' was not found.");
        using StreamReader reader = new(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return reader.ReadToEnd();
    }

    private static async Task ExecuteAsync(SqlConnection connection, SqlTransaction transaction, string sql)
    {
        await using SqlCommand command = new(sql, connection, transaction) { CommandTimeout = 300 };
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<object?> ScalarAsync(SqlConnection connection, SqlTransaction transaction, string sql)
    {
        await using SqlCommand command = new(sql, connection, transaction);
        return await command.ExecuteScalarAsync();
    }

    private static async Task<long> ScalarInt64Async(SqlConnection connection, SqlTransaction transaction, string sql)
    {
        return Convert.ToInt64(await ScalarAsync(connection, transaction, sql), CultureInfo.InvariantCulture);
    }

    private static async Task<string> ScalarStringAsync(SqlConnection connection, SqlTransaction transaction, string sql)
    {
        return Convert.ToString(await ScalarAsync(connection, transaction, sql), CultureInfo.InvariantCulture)!;
    }
}
