using GSS.Core.Entities;
using GSS.Core.Interfaces.Base;

namespace GSS.Core.Interfaces;

/// <summary>
/// <see cref="DesignAsset"/> data access. Reads leave <see cref="DesignAsset.Content"/> empty, except
/// <see cref="GetWithContentAsync"/>.
/// </summary>
public interface IDesignAssetRepository : IRepository<DesignAsset>
{
    /// <summary>The department's active image with these bytes' SHA-256; null when there is none.</summary>
    Task<DesignAsset?> GetByHashAsync(int departmentId, string sha256, CancellationToken cancellationToken = default);

    /// <summary>The active image with its bytes; null when there is none.</summary>
    Task<DesignAsset?> GetWithContentAsync(int designAssetId, CancellationToken cancellationToken = default);

    /// <summary>The IDs, of those given, of the department's active images.</summary>
    Task<IReadOnlyList<int>> FindInDepartmentAsync(
        IReadOnlyList<int> designAssetIds, int departmentId, CancellationToken cancellationToken = default);
}
