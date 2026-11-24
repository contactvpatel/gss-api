using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using FluentAssertions;
using GSS.Infrastructure.DbUp.Core;
using Xunit;

namespace GSS.ArchitectureTests;

/// <summary>Environment seeds are the same insert-only reference-data snapshot.</summary>
[Trait("Category", TestCategories.Unit)]
public partial class SeedScriptTests
{
    private const string ResourcePrefix = "GSS.Infrastructure.DbUp.";
    private const string ScriptName = "20261121-110000-GSS-005-Survey-Reference-Data.sql";
    private const string ExpectedSha256 = "473b025c659881bf6d41b5e2e8359c1d9b4a52db104659ed646a151f0dd7b275";

    private static readonly string[] ExpectedResources =
    [
        $"Seeds.Development.{ScriptName}",
        $"Seeds.QA.{ScriptName}",
        $"Seeds.UAT.{ScriptName}",
        $"Seeds.Production.{ScriptName}"
    ];

    private static readonly Assembly InfrastructureAssembly = typeof(DatabaseMigrationInitFilter).Assembly;

    [Fact]
    public void EmbeddedSeeds_MatchSupportedEnvironmentManifest()
    {
        string[] actual = [.. InfrastructureAssembly.GetManifestResourceNames()
            .Where(name => name.StartsWith(ResourcePrefix + "Seeds.", StringComparison.Ordinal))
            .Select(name => name[ResourcePrefix.Length..])];

        actual.Should().BeEquivalentTo(ExpectedResources);
        actual.Should().NotContain(name => name.StartsWith("Seeds.Testing.", StringComparison.Ordinal));
    }

    [Fact]
    public void EnvironmentSeeds_HaveIdenticalRecordedContent()
    {
        string[] hashes = [.. ExpectedResources.Select(resource => Hash(Read(resource)))];

        hashes.Should().OnlyContain(hash => hash == ExpectedSha256);
    }

    [Fact]
    public void EnvironmentSeeds_AreInsertOnlyAndDatabaseAgnostic()
    {
        string script = Read(ExpectedResources[0]);

        ForbiddenStatementRegex().IsMatch(script).Should().BeFalse();
        ThreePartNameRegex().IsMatch(script).Should().BeFalse();
        GoBatchRegex().IsMatch(script).Should().BeFalse();
        Regex.Matches(script, @"(?im)^IF NOT EXISTS\s*\(").Should().HaveCount(2719);

        InsertCount(script, "CodeGroup").Should().Be(16);
        InsertCount(script, "Code").Should().Be(66);
        InsertCount(script, "MisEntity").Should().Be(2632);
        InsertCount(script, "RegularExpression").Should().Be(5);
    }

    [Fact]
    public void EnvironmentSeeds_EnableOneIdentityTableAtATimeInDependencyOrder()
    {
        string script = Read(ExpectedResources[0]);
        string[] tables = ["CodeGroup", "Code", "MisEntity", "RegularExpression"];
        int previous = -1;

        foreach (string table in tables)
        {
            string on = $"SET IDENTITY_INSERT [dbo].[{table}] ON;";
            string off = $"SET IDENTITY_INSERT [dbo].[{table}] OFF;";
            script.Split(on, StringSplitOptions.None).Should().HaveCount(2);
            script.Split(off, StringSplitOptions.None).Should().HaveCount(2);

            int onIndex = script.IndexOf(on, StringComparison.Ordinal);
            int offIndex = script.IndexOf(off, StringComparison.Ordinal);
            onIndex.Should().BeGreaterThan(previous);
            offIndex.Should().BeGreaterThan(onIndex);
            previous = offIndex;
        }
    }

    private static int InsertCount(string script, string table)
    {
        return Regex.Matches(script, $@"(?im)^\s*INSERT INTO \[dbo\]\.\[{Regex.Escape(table)}\]").Count;
    }

    private static string Read(string resource)
    {
        using Stream? stream = InfrastructureAssembly.GetManifestResourceStream(ResourcePrefix + resource);
        stream.Should().NotBeNull($"embedded seed {resource} must exist");
        using StreamReader reader = new(stream!, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return reader.ReadToEnd();
    }

    private static string Hash(string text)
    {
        string normalized = text.TrimStart('\uFEFF').Replace("\r\n", "\n", StringComparison.Ordinal);
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(normalized)));
    }

    [GeneratedRegex(@"(?im)^\s*(CREATE|ALTER|DROP|UPDATE|DELETE|MERGE)\b")]
    private static partial Regex ForbiddenStatementRegex();

    [GeneratedRegex(@"(?i)\b[a-z_][a-z0-9_]*\s*\.\s*dbo\s*\.")]
    private static partial Regex ThreePartNameRegex();

    [GeneratedRegex(@"(?im)^\s*GO\s*$")]
    private static partial Regex GoBatchRegex();
}
