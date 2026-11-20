using System.Text.RegularExpressions;
using FluentAssertions;
using Xunit;

namespace GSS.ArchitectureTests;

/// <summary>
/// Repository SQL and migrations use <c>dbo</c> only: GSS creates no schema of its own, so neither the retired
/// <c>gss</c> schema nor a PostgreSQL-style <c>public</c> schema may appear.
/// </summary>
[Trait("Category", TestCategories.Unit)]
public partial class SchemaUsageTests
{
    [Fact]
    public void RepositorySql_NamesOnlyDbo()
    {
        string repositories = Path.Combine(RepositoryPaths.Root, "src", "GSS.Infrastructure", "Repositories");

        string[] offenders = [.. RepositoryPaths.SourceFiles()
            .Where(f => f.StartsWith(repositories, StringComparison.Ordinal))
            .SelectMany(f => File.ReadLines(f).Select((line, i) => (File: f, Line: i + 1, Text: line)))
            .Where(l => ForeignSchemaRegex().IsMatch(l.Text))
            .Select(l => $"{Path.GetRelativePath(RepositoryPaths.Root, l.File)}:{l.Line}")];

        offenders.Should().BeEmpty(because: "qualify tables with dbo; GSS has no schema of its own");
    }

    [Fact]
    public void Migrations_NameOnlyDbo_AndCreateNoSchema()
    {
        string scripts = Path.Combine(RepositoryPaths.Root, "src", "GSS.Infrastructure", "DbUp");

        string[] offenders = [.. Directory.EnumerateFiles(scripts, "*.sql", SearchOption.AllDirectories)
            .SelectMany(f => File.ReadLines(f).Select((line, i) => (File: f, Line: i + 1, Text: line)))
            .Where(l => ForeignSchemaRegex().IsMatch(l.Text) || CreateSchemaRegex().IsMatch(l.Text))
            .Select(l => $"{Path.GetRelativePath(RepositoryPaths.Root, l.File)}:{l.Line}")];

        offenders.Should().BeEmpty(because: "scripts create tables in dbo and never create a schema");
    }

    [Theory]
    [InlineData("SELECT [id] FROM [gss].[widgets]", true)]
    [InlineData("SELECT id FROM gss.widgets", true)]
    [InlineData(@"FROM ""public"".""colors""", true)]
    [InlineData("CAST(@Gender AS public.gender)", true)]
    [InlineData("SELECT [id] FROM [dbo].[widgets]", false)]
    [InlineData("using GSS.Infrastructure.Helpers;", false)]
    [InlineData("public sealed class WidgetRepository", false)]
    public void Rule_FlagsEverySchemaButDbo(string line, bool expected)
    {
        ForeignSchemaRegex().IsMatch(line).Should().Be(expected);
    }

    // Lower-case gss only: namespaces are GSS.*.
    [GeneratedRegex(@"\[gss\]\s*\.|(?<![\w.])gss\s*\.|(?i:\bpublic\s*\.|""public""\s*\.)")]
    private static partial Regex ForeignSchemaRegex();

    [GeneratedRegex(@"\bCREATE\s+SCHEMA\b", RegexOptions.IgnoreCase)]
    private static partial Regex CreateSchemaRegex();
}
