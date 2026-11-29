namespace GSS.Business.DTOs;

/// <summary>
/// An uploaded design image: a header image, background image or logo.
/// </summary>
public sealed record DesignAssetDto
{
    /// <summary>Image ID, used in the design settings that show an image.</summary>
    public int DesignAssetId { get; init; }

    /// <summary>The department whose designs may show the image.</summary>
    public int DepartmentId { get; init; }

    /// <summary><c>image/png</c>, <c>image/jpeg</c> or <c>image/webp</c>.</summary>
    public string ContentType { get; init; } = string.Empty;

    /// <summary>Size of the file in bytes.</summary>
    public int ByteLength { get; init; }

    /// <summary>Width in pixels.</summary>
    public int Width { get; init; }

    /// <summary>Height in pixels.</summary>
    public int Height { get; init; }
}
