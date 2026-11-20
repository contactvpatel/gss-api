using FluentAssertions;
using GSS.Infrastructure.DbUp.Core;
using GSS.UnitTests.Common;
using Xunit;

namespace GSS.UnitTests.Infrastructure.DbUp;

[Trait("Category", TestCategories.Unit)]
public class MigrationJournalTests
{
    [Fact]
    public void Journal_IsInTheServiceSchema()
    {
        MigrationJournal.QualifiedName.Should().Be("[dbo].[schemaversions]");
    }

    /// <summary>Pinned: a changed resource lets an old and a new version migrate the same database at once.</summary>
    [Fact]
    public void LockResource_IsStableAndNamesTheJournal()
    {
        MigrationJournal.LockResource.Should().Be("dbup-migrations:dbo.schemaversions");
    }

    [Fact]
    public void LockResource_FitsSpGetAppLock()
    {
        // sp_getapplock takes an nvarchar(255) resource name
        MigrationJournal.LockResource.Length.Should().BeLessThanOrEqualTo(255);
    }

    [Theory]
    [InlineData(5, "SET LOCK_TIMEOUT 5000;\r\nGO\r\n")]
    [InlineData(0, "SET LOCK_TIMEOUT -1;\r\nGO\r\n")]
    public void LockTimeoutPreprocessor_PrependsItsOwnBatch(int seconds, string header)
    {
        var preprocessor = new LockTimeoutPreprocessor(seconds);

        // Its own batch, so a script may start with CREATE PROCEDURE/VIEW (first statement of a batch).
        preprocessor.Process("CREATE VIEW [dbo].[v] AS SELECT 1 AS [x];")
            .Should().Be(header + "CREATE VIEW [dbo].[v] AS SELECT 1 AS [x];");
    }
}
