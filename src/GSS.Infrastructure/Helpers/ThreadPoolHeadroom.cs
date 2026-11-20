namespace GSS.Infrastructure.Helpers;

/// <summary>
/// SqlClient implements <c>BeginTransactionAsync</c>, <c>CommitAsync</c> and <c>RollbackAsync</c> with the base
/// class's synchronous fallback (it overrides none of them), so each one blocks a thread-pool thread for a database
/// round trip. At most one such call runs per write connection, so up to the write pool's size of threads can block at
/// once. The thread pool injects threads slowly above its minimum (the processor count), so a slow server would starve
/// request handling; raising the minimum by that bound lets the pool start them at once.
/// </summary>
public static class ThreadPoolHeadroom
{
    /// <summary>Raises the minimum worker threads to at least processor count + <paramref name="blockingCalls"/>; never lowers it.</summary>
    public static void Ensure(int blockingCalls)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(blockingCalls);
        ThreadPool.GetMinThreads(out int workers, out int completionPorts);
        int wanted = Environment.ProcessorCount + blockingCalls;
        if (workers < wanted)
        {
            ThreadPool.SetMinThreads(wanted, completionPorts);
        }
    }
}
