using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using FluentAssertions;
using GSS.Infrastructure.DbUp.Core;
using Xunit;

namespace GSS.ArchitectureTests;

/// <summary>
/// DbUp journals by file name, so scripts are append-only: never rename, delete or edit one.
/// </summary>
[Trait("Category", TestCategories.Unit)]
public partial class MigrationScriptTests
{
    private const string Prefix = "GSS.Infrastructure.DbUp.";

    // Append new scripts at the end of their folder; never rename or remove an entry, and never change a hash: an
    // applied script that changes is not re-run, so environments drift. Fix a script with a new one. A new script's
    // hash is in the failure message of EmbeddedScripts_MatchRecordedHashes.
    private static readonly (string Name, string Sha256)[] KnownScripts =
    [
        // The scaffold ships one generic script (Idempotency-Key storage); feature migrations are appended after it.
        // Rewritten for SQL Server on the SQL Server migration branch (never applied to a SQL Server outside development):
        // dbo.IdempotencyKey, no schema of its own, case-sensitive (binary) key.
        ("Migrations.20261119-140000-GSS-001-Idempotency-Key.sql", "0200dd10180f91857117ece6349470f75a1b22b4bc64ec8e54475fcb33469ba5"),
        // Copy of the production survey schema (types, tables and indexes; view and functions; procedures), created only
        // when missing.
        ("Migrations.20261121-100000-GSS-002-Survey-Tables.sql", "7662965314b3a59a9c9f69cee73ca84d43e6d178351c8da93fc53139b5a0043c"),
        ("Migrations.20261121-100100-GSS-003-Survey-View-Functions.sql", "e93c08470af44202a139a1b3133896b5d3993121d32d64bdf727e9b89ee2d0a8"),
        ("Migrations.20261121-100200-GSS-004-Survey-Procedures.sql", "f18853379d9106a97b048caed1df4d58215916683dfa076daa9c969316eee6ec"),
        // Side-by-side question layout: one nullable column.
        ("Migrations.20261126-120000-GSS-006-SurveyTemplate-LayoutRow.sql", "d218ed01dc7b8372bdaec86534f426ccf8377d65a1e16d9ba867efddcc542ad1"),
        // SurveyId indexes for the schedule, owner and coverage tables.
        ("Migrations.20261126-150000-GSS-007-Survey-Report-Step-Indexes.sql", "e84650309792c1c4c6644a476adb38e56e679d73802d9c95c3e549fc33eea98d"),
        // Indexes for the assignment, assignment owner and occurrence tables.
        ("Migrations.20261126-180000-GSS-008-Survey-Assignment-Indexes.sql", "adc965bdd1ddd95bc5bc2b08bd667d7137941d15667f4f4b5320ad8d23b905d6"),
        // A field rule can be switched off: SurveyFieldRule.IsActive, default 1.
        ("Migrations.20261128-100000-GSS-009-SurveyFieldRule-IsActive.sql", "0ca1ccfa8f8f0438ef2539e079e6f0fe9bf53242c71c94b24eb5876e35e469ac"),
        // A survey can show one section at a time: Survey.ShowSectionsAsSteps, default 0.
        ("Migrations.20261128-140000-GSS-010-Survey-ShowSectionsAsSteps.sql", "7210f52a9e55fda18531f61733c97feaa2a9cf84ebe782f9fd1af002bf07415f"),
        // Survey design: dbo.SurveyTheme (with the Ocean and Garden GSS themes) and dbo.SurveyDesign.
        ("Migrations.20261128-180000-GSS-011-Survey-Design.sql", "98ebdd0ec9b90fc6753fcd5d1a2e7a4201a9f395dff9ba36dca051f5b4350134"),
        // Survey design images: dbo.DesignAsset, and one theme name per department.
        ("Migrations.20261129-090000-GSS-012-Design-Assets.sql", "23c71d6f5361e257ce438026267b2ce971c9e330fabfd0dbf356323b867db28c"),
        // Survey design history: dbo.SurveyDesignVersion, one row per Design step save.
        ("Migrations.20261130-090000-GSS-013-Survey-Design-Versions.sql", "687ce6209f06ec60e690ec281d8fbbb26e841e84891d75d300f5885d46905adf"),
        // Legacy survey entry: dbo.SurveyLaunch (respondent context) and dbo.SurveyCompletionOutbox (host callbacks).
        ("Migrations.20261130-120000-GSS-014-Survey-Launch-And-Completion-Outbox.sql", "4d3cbabbbfa821ba17bc54259778b5a20045772204e02f6b42c5231da1561e2e"),
        // A survey can show each question beside its answer: Survey.ShowQuestionsSideBySide, default 0.
        ("Migrations.20261206-140000-GSS-015-Survey-ShowQuestionsSideBySide.sql", "ff29a22f4501fa3b136dc3df49870647bb7f522ea163786f676b3db83188f9a0"),
        // Options of a question's type (decimal places, currency, consent terms): Question.Settings, nullable JSON.
        ("Migrations.20261206-150000-GSS-016-Question-Settings.sql", "48f99edb243b2ee0dd0f9f8dc6db931c4aed4252bd3b4abe76f2d08c2b6c00c1"),
        // Reports read Signature answers as text: vw_ResponseValues and GetResponseValue.
        ("Migrations.20261206-150100-GSS-017-Report-Values-For-New-Question-Types.sql", "1308b77c00cd9ab03587700b0b7f0597ce0a0bae923e918a22d9afb213beacb3"),
        // "Reorder Response Options" is named "Ranking" (seed GSS-020): SurveyDataAnalysis matches the new name.
        ("Migrations.20261207-100000-GSS-019-Ranking-Question-Type.sql", "3b6e8cde6f883f54829ac2fb907ff82c1665e2cd53abf9275a53aad9d5dfcdab"),
        // Logic and branching: dbo.SurveyFieldRuleBranch (show, hide or go to a section, end the survey); the legacy app never reads it.
        ("Migrations.20261207-120000-GSS-021-SurveyFieldRule-Branches.sql", "a490d7d42eaed23f7d0c12d517619fb54de782bade818a53f2423761b8d5ca60"),
        ("Migrations.20261207-140000-GSS-022-SurveyFieldRule-Effects.sql", "bd27d609d82a7b8fc9e604a3766caf22337b3bf26e69f8c726bef83f980fe847"),
        ("Migrations.20261208-100000-GSS-023-Survey-Response-Export.sql", "575ac57d076776e6911e957b0256eee660d532b7a11fe9b85d1011bbc8e97129"),
        ("Migrations.20261211-100000-GSS-024-Survey-Share-Links.sql", "5f9ef088d316b72c1262f902040590b0e3820983c1936dad2d183f9b03c1e473"),
        // The dbo.SurveyResponse index of the share link queries, built online and resumable where the edition allows it (GSS-024 built it offline before its release).
        ("Migrations.20261211-110000-GSS-025-SurveyResponse-ShareLink-Index-NoTransaction.sql", "a7d5bc5719a44ab4d87d216fefd9b86c158f259d6524314c18a2db978225401e"),
    ];

    private static readonly Assembly InfrastructureAssembly = typeof(DatabaseMigrationInitFilter).Assembly;

    [Fact]
    public void EmbeddedScripts_MatchAppendOnlyList()
    {
        string[] embedded = [.. InfrastructureAssembly.GetManifestResourceNames()
            .Where(n => n.StartsWith(Prefix + "Migrations.", StringComparison.Ordinal) && n.EndsWith(".sql", StringComparison.Ordinal))
            .Select(n => n[Prefix.Length..])];

        embedded.Should().BeEquivalentTo(KnownScripts.Select(s => s.Name),
            because: "applied scripts must never be renamed or deleted, and new scripts must be added to KnownScripts");
    }

    [Fact]
    public void EmbeddedScripts_MatchRecordedHashes()
    {
        string[] changed = [.. KnownScripts
            .Select(s => (s.Name, s.Sha256, Actual: ContentHash(Prefix + s.Name)))
            .Where(s => !string.Equals(s.Sha256, s.Actual, StringComparison.Ordinal))
            .Select(s => $"{s.Name}: recorded {s.Sha256}, actual {s.Actual}")];

        changed.Should().BeEmpty(
            because: "an applied script is never re-run, so editing it leaves environments different; add a new script instead");
    }

    [Theory]
    [InlineData("SELECT 1;\nSELECT 2;\n")]
    [InlineData("SELECT 1;\r\nSELECT 2;\r\n")]
    [InlineData("\uFEFFSELECT 1;\r\nSELECT 2;\n")]
    public void ContentHash_IgnoresLineEndingsAndBom(string text)
    {
        Hash(Encoding.UTF8.GetBytes(text)).Should().Be(Hash(Encoding.UTF8.GetBytes("SELECT 1;\nSELECT 2;\n")),
            because: "a checkout with other line endings (git autocrlf) is the same script");
    }

    /// <summary>SHA-256 of the script with any BOM dropped and CRLF as LF, so the checkout's line endings don't matter.</summary>
    private static string ContentHash(string resourceName)
    {
        using var stream = InfrastructureAssembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Embedded script '{resourceName}' not found.");
        using MemoryStream buffer = new();
        stream.CopyTo(buffer);
        return Hash(buffer.ToArray());
    }

    private static string Hash(byte[] bytes)
    {
        string text = Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF').Replace("\r\n", "\n", StringComparison.Ordinal);
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    }

    [Fact]
    public void KnownScripts_AreAscendingPerFolder()
    {
        foreach (var folder in KnownScripts.Select(s => s.Name).GroupBy(s => s[..s.LastIndexOf('.', s.Length - 5)]))
        {
            folder.Should().BeInAscendingOrder(StringComparer.Ordinal,
                because: $"a new script in {folder.Key} needs a later timestamp than the scripts already applied");
        }
    }

    [Fact]
    public void ScriptNames_FollowConvention()
    {
        foreach (string script in KnownScripts.Select(s => s.Name))
        {
            string fileName = script[(script.LastIndexOf('.', script.Length - 5) + 1)..];
            ScriptNamePattern().IsMatch(fileName).Should().BeTrue(
                because: $"'{fileName}' must look like yyyyMMdd-HHmmss-TICKET-NNN-Description.sql");
        }
    }

    [GeneratedRegex(@"^\d{8}-\d{6}-[A-Z]+-\d{3}-[A-Za-z0-9-]+\.sql$")]
    private static partial Regex ScriptNamePattern();
}
