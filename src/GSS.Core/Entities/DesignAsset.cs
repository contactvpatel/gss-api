namespace GSS.Core.Entities;

/// <summary>
/// An image a survey design shows (<c>dbo.DesignAsset</c>): a header image, background image or logo, owned by one
/// department. The bytes never change after upload, so an asset is identified by its content's SHA-256 within the
/// department.
/// </summary>
public class DesignAsset : EntityBase
{
    /// <summary>Identity column.</summary>
    public int DesignAssetId { get; set; }

    /// <inheritdoc />
    public override int Id
    {
        get => DesignAssetId;
        set => DesignAssetId = value;
    }

    /// <summary>The department whose designs may show the image.</summary>
    public int DepartmentId { get; set; }

    /// <summary><c>image/png</c>, <c>image/jpeg</c> or <c>image/webp</c>, from the file's own bytes.</summary>
    public string ContentType { get; set; } = string.Empty;

    /// <summary>SHA-256 of <see cref="Content"/>, as 64 lower-case hex digits.</summary>
    public string Sha256 { get; set; } = string.Empty;

    /// <summary>Size of <see cref="Content"/> in bytes.</summary>
    public int ByteLength { get; set; }

    /// <summary>Width in pixels.</summary>
    public int Width { get; set; }

    /// <summary>Height in pixels.</summary>
    public int Height { get; set; }

    /// <summary>The image file; empty when read without its content.</summary>
    public byte[] Content { get; set; } = [];
}
