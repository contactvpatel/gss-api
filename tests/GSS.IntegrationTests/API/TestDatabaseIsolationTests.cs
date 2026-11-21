using System.Data;
using FluentAssertions;
using GSS.Infrastructure.Interfaces;
using GSS.IntegrationTests.Fixtures;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace GSS.IntegrationTests.API;

/// <summary>Guards against the API under test writing to the developer database.</summary>
[Collection("IntegrationDatabase")]
[Trait("Category", TestCategories.Integration)]
public class TestDatabaseIsolationTests(WebAppFactory factory) : ApiIntegrationTestBase(factory)
{
    [Fact]
    public void AppUnderTest_ReadAndWrite_PointAtTestDatabase()
    {
        var configuration = Factory.Services.GetRequiredService<IConfiguration>();

        configuration["DbConnectionSettings:Write:DatabaseName"].Should().Be(TestDatabaseSettings.DatabaseName);
        configuration["DbConnectionSettings:Read:DatabaseName"].Should().Be(TestDatabaseSettings.DatabaseName);

        var connections = Factory.Services.GetRequiredService<IDapperConnectionFactory>();
        using IDbConnection write = connections.CreateWriteConnection();
        using IDbConnection read = connections.CreateReadConnection();
        write.Database.Should().Be(TestDatabaseSettings.DatabaseName);
        read.Database.Should().Be(TestDatabaseSettings.DatabaseName);
    }

    /// <summary>Migrations put the journal and every application table in dbo and create no schema of their own.</summary>
    [Fact]
    public async Task Migrations_UseDbo_AndCreateNoSchema()
    {
        await ResetDatabaseAsync();

        (await ScalarAsync("SELECT COUNT(*) FROM sys.schemas WHERE name = 'gss'")).Should().Be(0);
        (await ScalarAsync("SELECT COUNT(*) FROM sys.tables WHERE schema_id = SCHEMA_ID('dbo') AND name COLLATE Latin1_General_100_BIN2 IN ('SchemaVersions', 'IdempotencyKey')"))
            .Should().Be(2);
    }

    /// <summary>Money is numeric(19,4) (decimal): money/smallmoney round in arithmetic and are SQL Server-only.</summary>
    [Fact]
    public async Task NoColumn_UsesTheMoneyType()
    {
        await ResetDatabaseAsync();

        (await ScalarAsync("""
            SELECT COUNT(*) FROM sys.columns AS c
            JOIN sys.tables AS t ON t.object_id = c.object_id
            WHERE t.schema_id = SCHEMA_ID('dbo') AND TYPE_NAME(c.system_type_id) IN ('money', 'smallmoney')
            """)).Should().Be(0);
    }

    /// <summary>
    /// A table a foreign key references cannot be truncated: the reset empties it with DELETE, children included, and
    /// restarts its identity, so the first feature with a foreign key does not break every test.
    /// </summary>
    [Fact]
    public async Task Reset_EmptiesTablesLinkedByForeignKeys_AndRestartsTheirIdentities()
    {
        await ResetDatabaseAsync();
        await ExecuteAsync("""
            IF OBJECT_ID(N'[dbo].[fkchild_probe]') IS NOT NULL DROP TABLE [dbo].[fkchild_probe];
            IF OBJECT_ID(N'[dbo].[fkparent_probe]') IS NOT NULL DROP TABLE [dbo].[fkparent_probe];
            CREATE TABLE [dbo].[fkparent_probe] ([id] INT IDENTITY(1,1) PRIMARY KEY);
            CREATE TABLE [dbo].[fkchild_probe] ([id] INT IDENTITY(1,1) PRIMARY KEY, [parentid] INT NOT NULL REFERENCES [dbo].[fkparent_probe] ([id]));
            INSERT INTO [dbo].[fkparent_probe] DEFAULT VALUES;
            INSERT INTO [dbo].[fkchild_probe] ([parentid]) VALUES (1);
            """);
        try
        {
            await ResetDatabaseAsync();

            (await ScalarAsync("SELECT COUNT(*) FROM [dbo].[fkparent_probe]")).Should().Be(0);
            (await ScalarAsync("SELECT COUNT(*) FROM [dbo].[fkchild_probe]")).Should().Be(0);
            await ExecuteAsync("INSERT INTO [dbo].[fkparent_probe] DEFAULT VALUES;");
            (await ScalarAsync("SELECT MAX([id]) FROM [dbo].[fkparent_probe]")).Should().Be(1, "identities restart");
            (await ScalarAsync("SELECT COUNT(*) FROM sys.foreign_keys WHERE parent_object_id = OBJECT_ID(N'[dbo].[fkchild_probe]') AND is_not_trusted = 0"))
                .Should().Be(1, "the foreign key is checked again afterwards");
        }
        finally
        {
            await ExecuteAsync("DROP TABLE [dbo].[fkchild_probe]; DROP TABLE [dbo].[fkparent_probe];");
        }
    }

    /// <summary>The reset discovers tables from the catalog and leaves DbUp's journal intact.</summary>
    [Fact]
    public async Task Reset_EmptiesEveryServiceTable_AndKeepsTheJournal()
    {
        await ResetDatabaseAsync();
        try { await ExecuteAsync("DROP TABLE [dbo].[reset_probe]"); } catch { }
        await ExecuteAsync("CREATE TABLE [dbo].[reset_probe] ([id] INT IDENTITY(1,1) PRIMARY KEY, [note] NVARCHAR(MAX))");
        await ExecuteAsync("INSERT INTO [dbo].[reset_probe] ([note]) VALUES ('x')");
        try
        {
            await ResetDatabaseAsync();

            (await ScalarAsync("SELECT COUNT(*) FROM [dbo].[reset_probe]")).Should().Be(0);
            (await ScalarAsync("SELECT COUNT(*) FROM sys.objects WHERE schema_id = SCHEMA_ID('dbo') AND name COLLATE Latin1_General_100_BIN2 = 'SchemaVersions'"))
                .Should().Be(1, "the journal table survives so applied scripts are not forgotten");
            await ExecuteAsync("INSERT INTO [dbo].[reset_probe] ([note]) VALUES ('y');");
            (await ScalarAsync("SELECT IDENT_CURRENT('[dbo].[reset_probe]')")).Should().Be(1, "identities restart");
        }
        finally
        {
            await ExecuteAsync("IF EXISTS (SELECT 1 FROM sys.objects WHERE object_id = OBJECT_ID(N'[dbo].[reset_probe]') AND type IN ('U')) DROP TABLE [dbo].[reset_probe];");
        }
    }

    private static async Task ExecuteAsync(string sql)
    {
        await using SqlConnection connection = new(TestDatabaseSettings.ConnectionString());
        await connection.OpenAsync();
        await using SqlCommand command = new(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<long> ScalarAsync(string sql)
    {
        await using SqlConnection connection = new(TestDatabaseSettings.ConnectionString());
        await connection.OpenAsync();
        await using SqlCommand command = new(sql, connection);
        return Convert.ToInt64(await command.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
    }
}
