using FluentAssertions;
using GSS.Api.Helpers;
using GSS.UnitTests.Common;
using Xunit;

namespace GSS.UnitTests.API.Helpers;

[Trait("Category", TestCategories.Unit)]
public sealed class LocalEnvFileTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("gss-env-").FullName;

    [Fact]
    public void Find_WalksUpToTheRepositoryRoot()
    {
        string repo = Directory.CreateDirectory(Path.Combine(_root, "repo")).FullName;
        File.WriteAllText(Path.Combine(repo, "GSS.slnx"), string.Empty);
        File.WriteAllText(Path.Combine(repo, LocalEnvFile.FileName), "KEY=value");
        string start = Directory.CreateDirectory(Path.Combine(repo, "src", "GSS.Api")).FullName;

        LocalEnvFile.Find(start).Should().Be(Path.Combine(repo, LocalEnvFile.FileName));
    }

    [Fact]
    public void Find_IgnoresAFileAboveTheRepositoryRoot()
    {
        File.WriteAllText(Path.Combine(_root, LocalEnvFile.FileName), "KEY=value");
        string repo = Directory.CreateDirectory(Path.Combine(_root, "repo")).FullName;
        File.WriteAllText(Path.Combine(repo, "GSS.slnx"), string.Empty);

        LocalEnvFile.Find(repo).Should().BeNull();
    }

    public void Dispose()
    {
        Directory.Delete(_root, recursive: true);
    }
}
