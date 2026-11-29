namespace GSS.Business.DTOs;

/// <summary>
/// An image's file, as downloaded.
/// </summary>
public sealed record DesignAssetFileDto
{
    /// <summary><c>image/png</c>, <c>image/jpeg</c> or <c>image/webp</c>.</summary>
    public string ContentType { get; init; } = string.Empty;

    /// <summary>SHA-256 of the bytes, as lower-case hex: the image never changes, so it is also its entity tag.</summary>
    public string Sha256 { get; init; } = string.Empty;

    /// <summary>The file.</summary>
    public byte[] Content { get; init; } = [];
}
