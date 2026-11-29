using System.Security.Cryptography;
using GSS.Business.DTOs;
using GSS.Business.Helpers;
using GSS.Business.Models;
using GSS.Business.Services.Interfaces;
using GSS.Core.Entities;
using GSS.Core.Interfaces;
using Microsoft.Extensions.Logging;

namespace GSS.Business.Services;

/// <summary>
/// Images survey designs show, stored in the database by content: an image is found again by its SHA-256 within the
/// department, so the same file is stored once however often it is uploaded. Two uploads of a new file at the same
/// moment can still race; the unique index rejects the second (409) and its retry finds the first.
/// </summary>
public class DesignAssetService(IDesignAssetRepository assetRepository, ILogger<DesignAssetService> logger)
    : IDesignAssetService
{
    /// <inheritdoc />
    public async Task<Result<DesignAssetDto>> UploadAsync(
        int departmentId, byte[] content, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (DesignImages.Check(content, out var info) is { } error)
        {
            return Result<DesignAssetDto>.Failure(error);
        }

        string sha256 = Convert.ToHexStringLower(SHA256.HashData(content));
        var existing = await assetRepository.GetByHashAsync(departmentId, sha256, cancellationToken).ConfigureAwait(false);
        if (existing is not null)
        {
            return Result<DesignAssetDto>.Success(ToDto(existing));
        }

        var added = await assetRepository.AddAsync(
            new DesignAsset
            {
                DepartmentId = departmentId,
                ContentType = info!.ContentType,
                Sha256 = sha256,
                ByteLength = content.Length,
                Width = info.Width,
                Height = info.Height,
                Content = content
            },
            cancellationToken).ConfigureAwait(false);
        logger.LogInformation(
            "Design asset {DesignAssetId} uploaded for department {DepartmentId}", added.DesignAssetId, departmentId);
        return Result<DesignAssetDto>.Success(ToDto(added));
    }

    /// <inheritdoc />
    public async Task<Result<DesignAssetFileDto>> GetFileAsync(
        int designAssetId, IReadOnlyList<int> departmentIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(departmentIds);
        var asset = await assetRepository.GetWithContentAsync(designAssetId, cancellationToken).ConfigureAwait(false);
        if (asset is null || !departmentIds.Contains(asset.DepartmentId))
        {
            return Result<DesignAssetFileDto>.NotFound();
        }

        return Result<DesignAssetFileDto>.Success(
            new DesignAssetFileDto { ContentType = asset.ContentType, Sha256 = asset.Sha256, Content = asset.Content });
    }

    private static DesignAssetDto ToDto(DesignAsset asset)
    {
        return new DesignAssetDto
        {
            DesignAssetId = asset.DesignAssetId,
            DepartmentId = asset.DepartmentId,
            ContentType = asset.ContentType,
            ByteLength = asset.ByteLength,
            Width = asset.Width,
            Height = asset.Height
        };
    }
}
