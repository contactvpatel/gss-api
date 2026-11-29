using Asp.Versioning;
using GSS.Api.Authorization;
using GSS.Api.Models;
using GSS.Business.DTOs;
using GSS.Business.Helpers;
using GSS.Business.Services.Interfaces;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;

namespace GSS.Api.Controllers;

/// <summary>
/// Images survey designs show: header images, background images and logos. Each belongs to one department; an image
/// of a department the caller can't manage is answered like a missing one (404).
/// </summary>
[ApiController]
[ApiVersion("1")]
[Route("api/v{version:apiVersion}/design-assets")]
[Produces("application/json")]
public class DesignAssetController(IDesignAssetService designAssetService, IDepartmentAccessScopeProvider scopeProvider)
    : ApiControllerBase
{
    /// <summary>Request size for an upload: the largest image plus room for the multipart framing and the department field.</summary>
    internal const long MaxUploadRequestBytes = DesignImages.MaxBytes + (64 * 1024);

    /// <summary>
    /// The image never changes (its ID names fixed bytes), so the browser may keep it for a year without asking. Never
    /// <c>public</c>: only the caller may see it.
    /// </summary>
    internal const string CacheControlValue = "private, max-age=31536000, immutable";

    private const string EntityName = "Design asset";

    /// <summary>
    /// Uploads a PNG, JPEG or WebP image of at most 2 MB and 4000 × 4000 pixels for one of the caller's departments.
    /// Uploading the same file again returns the image already stored, so a retry is safe without an idempotency key.
    /// </summary>
    /// <param name="departmentId">The department whose designs may show the image.</param>
    /// <param name="file">The image file.</param>
    /// <returns>201 with the image, 400 for a file that is not an accepted image, or 404 if the department is not one of the caller's.</returns>
    // No [Idempotent]: a retried multipart request has a new boundary, so its hash would differ and the retry get a 422.
    // The upload is safe to repeat anyway, because the same bytes find the stored image.
    [HttpPost]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(MaxUploadRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxUploadRequestBytes)]
    [AsmAuthorize(ModuleCode.Surveys, AccessType.Update)]
    [ProducesResponseType(typeof(Response<DesignAssetDto>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(Response<DesignAssetDto>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(Response<DesignAssetDto>), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<Response<DesignAssetDto>>> Upload(
        [FromForm] int departmentId, IFormFile? file, CancellationToken cancellationToken)
    {
        if (await scopeProvider.GetScopeAsync(HttpContext, cancellationToken) is not { } scope)
        {
            return ForbiddenResponse<DesignAssetDto>("Access denied");
        }

        if (!scope.ManageableDepartmentIds.Contains(departmentId))
        {
            return HandleNotFound<DesignAssetDto>("Department", "ID", departmentId);
        }

        if (file is null || file.Length == 0)
        {
            return BadRequestResponse<DesignAssetDto>("Validation failed", "An image file is required.");
        }

        if (file.Length > DesignImages.MaxBytes)
        {
            return BadRequestResponse<DesignAssetDto>(
                "Validation failed", $"The image is larger than {DesignImages.MaxBytes / (1024 * 1024)} MB.");
        }

        byte[] content = new byte[file.Length];
        await using (var stream = file.OpenReadStream())
        {
            await stream.ReadExactlyAsync(content, cancellationToken);
        }

        return await CreateResourceOrErrorAsync(
            ct => designAssetService.UploadAsync(departmentId, content, ct),
            nameof(Download),
            a => new { id = a.DesignAssetId },
            "Design asset uploaded successfully",
            cancellationToken);
    }

    /// <summary>
    /// Downloads an image. Its entity tag is the file's SHA-256, and a matching <c>If-None-Match</c> gets 304.
    /// </summary>
    /// <param name="id">Image ID.</param>
    /// <returns>The image file, 304, or 404.</returns>
    [HttpGet("{id:int:min(1)}")]
    [AsmAuthorize(ModuleCode.Surveys, AccessType.View)]
    [ProducesResponseType(typeof(Stream), StatusCodes.Status200OK, "image/png", "image/jpeg", "image/webp")]
    [ProducesResponseType(StatusCodes.Status304NotModified)]
    [ProducesResponseType(typeof(Response<object>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Download([FromRoute] int id, CancellationToken cancellationToken)
    {
        if (await scopeProvider.GetScopeAsync(HttpContext, cancellationToken) is not { } scope)
        {
            return ForbiddenResponse<object>("Access denied");
        }

        var result = await designAssetService.GetFileAsync(id, scope.ManageableDepartmentIds, cancellationToken);
        if (!result.IsSuccess)
        {
            return HandleNotFound<object>(EntityName, "ID", id);
        }

        var image = result.Value;
        Response.Headers.CacheControl = CacheControlValue;

        // FileContentResult answers a matching If-None-Match with 304 itself.
        return File(image.Content, image.ContentType, lastModified: null, entityTag: new EntityTagHeaderValue($"\"{image.Sha256}\""));
    }
}
