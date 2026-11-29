using GSS.Business.DTOs;
using GSS.Business.Models;

namespace GSS.Business.Services.Interfaces;

/// <summary>
/// Images survey designs show: header images, background images and logos.
/// </summary>
public interface IDesignAssetService
{
    /// <summary>
    /// Stores an image for the department (the caller has checked the department is in scope). The same bytes give the
    /// same image, so a retried upload returns the image already stored.
    /// </summary>
    Task<Result<DesignAssetDto>> UploadAsync(int departmentId, byte[] content, CancellationToken cancellationToken = default);

    /// <summary>The image's file; not found when it does not exist or is outside the departments.</summary>
    Task<Result<DesignAssetFileDto>> GetFileAsync(
        int designAssetId, IReadOnlyList<int> departmentIds, CancellationToken cancellationToken = default);
}
