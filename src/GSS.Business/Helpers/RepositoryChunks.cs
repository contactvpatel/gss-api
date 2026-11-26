using GSS.Core.Entities;
using GSS.Core.Helpers;
using GSS.Core.Interfaces.Base;

namespace GSS.Business.Helpers;

/// <summary>Writes that may hold more rows than one batch takes.</summary>
internal static class RepositoryChunks
{
    /// <summary>Adds the rows in batches, setting their IDs; no rows is no write. Call inside a Unit of Work.</summary>
    public static async Task AddInChunksAsync<TEntity>(
        this IRepository<TEntity> repository, IReadOnlyList<TEntity> rows, CancellationToken cancellationToken)
        where TEntity : EntityBase
    {
        foreach (var chunk in rows.Chunk(BatchLimits.MaxBatchSize))
        {
            await repository.AddRangeAsync(chunk, cancellationToken).ConfigureAwait(false);
        }
    }
}
