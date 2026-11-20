using FluentAssertions;
using GSS.Infrastructure.Helpers;
using GSS.UnitTests.Common;
using Xunit;

namespace GSS.UnitTests.Infrastructure.Helpers;

/// <summary>SqlClient's transaction calls block a thread each: the minimum leaves room for one per write connection.</summary>
[Trait("Category", TestCategories.Unit)]
public class ThreadPoolHeadroomTests
{
    [Fact]
    public void Ensure_RaisesTheMinimumToProcessorsPlusBlockingCalls_AndNeverLowersIt()
    {
        ThreadPoolHeadroom.Ensure(20);
        ThreadPool.GetMinThreads(out int workers, out _);
        workers.Should().BeGreaterThanOrEqualTo(Environment.ProcessorCount + 20);

        ThreadPoolHeadroom.Ensure(0);
        ThreadPool.GetMinThreads(out int after, out _);
        after.Should().Be(workers);
    }
}
