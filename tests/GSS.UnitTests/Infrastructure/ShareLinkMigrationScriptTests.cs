using System.Reflection;
using FluentAssertions;
using GSS.Core.Models;
using GSS.Infrastructure.DbUp.Core;
using GSS.UnitTests.Common;
using Xunit;

namespace GSS.UnitTests.Infrastructure;

/// <summary>The GSS-024 script and the launch source constants must agree, or a launch insert fails the CHECK.</summary>
[Trait("Category", TestCategories.Unit)]
public class ShareLinkMigrationScriptTests
{
    private const string Resource = "GSS.Infrastructure.DbUp.Migrations.20261211-100000-GSS-024-Survey-Share-Links.sql";

    private const string Resource25 =
        "GSS.Infrastructure.DbUp.Migrations.20261211-110000-GSS-025-SurveyResponse-ShareLink-Index-NoTransaction.sql";

    [Fact]
    public void LaunchSourceCheck_ListsEverySurveyLaunchSource()
    {
        string script = ReadScript();
        string[] sources = [.. typeof(SurveyLaunchSources).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Select(f => (string)f.GetRawConstantValue()!)];

        sources.Should().BeEquivalentTo(["LegacyUrl", "HostApi", "PublicLink", "SsoLink"]);
        string check = script[script.IndexOf("ADD CONSTRAINT [CK_SurveyLaunch_Source]", StringComparison.Ordinal)..];
        check = check[..check.IndexOf(';', StringComparison.Ordinal)];
        foreach (string source in sources)
        {
            check.Should().Contain($"N'{source}'");
        }
    }

    [Fact]
    public void Script_IsGuardedSoItCanRunAgain()
    {
        string script = ReadScript();

        script.Should().Contain("OBJECT_ID(N'[dbo].[SurveyShareLink]', N'U') IS NULL");
        script.Should().Contain("COL_LENGTH(N'[dbo].[SurveyLaunch]', N'ConsumedAt') IS NULL");
        script.Should().Contain("NOT LIKE N'%PublicLink%'");
    }

    [Fact]
    public void ShareLinkScript_BuildsNoIndexOnTheLegacyResponseTable()
    {
        ReadScript().Should().NotContain("[dbo].[SurveyResponse]",
            because: "an offline index build on dbo.SurveyResponse blocks writes; GSS-025 builds it online");
    }

    [Fact]
    public void ResponseIndexScript_IsGuardedOnlineResumableWhereSupportedAndNamedNoTransaction()
    {
        Resource25.Should().EndWith("-NoTransaction.sql");
        string script = ReadScript(Resource25);

        script.Should().Contain("IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_SurveyResponse_SurveyId_ApplicationId_CreatedBy'");
        script.Should().Contain("([SurveyId], [ApplicationId], [CreatedBy])");
        script.Should().Contain("WHERE [IsDeleted] = 0");
        script.Should().Contain("WITH (ONLINE = ON, RESUMABLE = ON)");
    }

    private static string ReadScript(string resource = Resource)
    {
        using var stream = typeof(DatabaseMigrationInitFilter).Assembly.GetManifestResourceStream(resource)
            ?? throw new InvalidOperationException($"Embedded script '{resource}' not found.");
        using StreamReader reader = new(stream);
        return reader.ReadToEnd();
    }
}
