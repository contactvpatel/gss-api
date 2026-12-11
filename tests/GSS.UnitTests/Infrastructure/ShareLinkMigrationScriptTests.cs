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

    private static string ReadScript()
    {
        using var stream = typeof(DatabaseMigrationInitFilter).Assembly.GetManifestResourceStream(Resource)
            ?? throw new InvalidOperationException($"Embedded script '{Resource}' not found.");
        using StreamReader reader = new(stream);
        return reader.ReadToEnd();
    }
}
