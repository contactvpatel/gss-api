using System.Buffers.Binary;

namespace GSS.Business.Helpers;

/// <summary>
/// What an uploaded design image is, read from its own bytes, never from its file name or the content type the client
/// sent. Only PNG, JPEG and WebP are accepted: SVG can carry script, and the renderer needs nothing else.
/// </summary>
public static class DesignImages
{
    /// <summary>The largest image file, in bytes (2 MB).</summary>
    public const int MaxBytes = 2 * 1024 * 1024;

    /// <summary>The largest width or height, in pixels.</summary>
    public const int MaxSide = 4000;

    /// <summary>An image's type and size in pixels.</summary>
    /// <param name="ContentType"><c>image/png</c>, <c>image/jpeg</c> or <c>image/webp</c>.</param>
    /// <param name="Width">Width in pixels.</param>
    /// <param name="Height">Height in pixels.</param>
    public sealed record ImageInfo(string ContentType, int Width, int Height);

    /// <summary>Why the bytes can't be stored as a design image; null when they can.</summary>
    public static string? Check(ReadOnlySpan<byte> content, out ImageInfo? info)
    {
        info = null;
        if (content.IsEmpty)
        {
            return "The file is empty.";
        }

        if (content.Length > MaxBytes)
        {
            return $"The image is larger than {MaxBytes / (1024 * 1024)} MB.";
        }

        info = ReadPng(content) ?? ReadJpeg(content) ?? ReadWebp(content);
        if (info is null)
        {
            return "The file is not a PNG, JPEG or WebP image.";
        }

        if (info.Width < 1 || info.Height < 1 || info.Width > MaxSide || info.Height > MaxSide)
        {
            string error = $"The image is {info.Width} × {info.Height} pixels; the largest is {MaxSide} × {MaxSide}.";
            info = null;
            return error;
        }

        return null;
    }

    private static ImageInfo? ReadPng(ReadOnlySpan<byte> b)
    {
        // Signature, then the IHDR chunk: length (4), "IHDR", width (4), height (4), big-endian.
        ReadOnlySpan<byte> signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        if (b.Length < 24 || !b[..8].SequenceEqual(signature) || !b.Slice(12, 4).SequenceEqual("IHDR"u8))
        {
            return null;
        }

        uint width = BinaryPrimitives.ReadUInt32BigEndian(b.Slice(16, 4));
        uint height = BinaryPrimitives.ReadUInt32BigEndian(b.Slice(20, 4));
        return new ImageInfo("image/png", Clamp(width), Clamp(height));
    }

    private static ImageInfo? ReadJpeg(ReadOnlySpan<byte> b)
    {
        if (b.Length < 4 || b[0] != 0xFF || b[1] != 0xD8 || b[2] != 0xFF)
        {
            return null;
        }

        // Walk the segments to the first start-of-frame marker, which holds the height and width.
        int position = 2;
        while (position + 3 < b.Length)
        {
            if (b[position] != 0xFF)
            {
                return null;
            }

            byte marker = b[position + 1];
            if (marker == 0xFF)
            {
                position++; // fill byte
                continue;
            }

            if (marker is 0xD8 or 0x01 or (>= 0xD0 and <= 0xD7))
            {
                position += 2; // markers without a length
                continue;
            }

            if (marker is 0xD9 or 0xDA)
            {
                return null; // end of image, or the scan began before any frame header
            }

            int length = BinaryPrimitives.ReadUInt16BigEndian(b.Slice(position + 2, 2));
            if (length < 2)
            {
                return null;
            }

            bool isFrame = marker is >= 0xC0 and <= 0xCF and not 0xC4 and not 0xC8 and not 0xCC;
            if (isFrame)
            {
                if (position + 9 > b.Length)
                {
                    return null;
                }

                int height = BinaryPrimitives.ReadUInt16BigEndian(b.Slice(position + 5, 2));
                int width = BinaryPrimitives.ReadUInt16BigEndian(b.Slice(position + 7, 2));
                return new ImageInfo("image/jpeg", width, height);
            }

            position += 2 + length;
        }

        return null;
    }

    private static ImageInfo? ReadWebp(ReadOnlySpan<byte> b)
    {
        if (b.Length < 30 || !b[..4].SequenceEqual("RIFF"u8) || !b.Slice(8, 4).SequenceEqual("WEBP"u8))
        {
            return null;
        }

        var chunk = b.Slice(12, 4);
        if (chunk.SequenceEqual("VP8 "u8))
        {
            // Lossy: a 3-byte frame tag, the start code 9D 01 2A, then 14-bit width and height, little-endian.
            if (b[23] != 0x9D || b[24] != 0x01 || b[25] != 0x2A)
            {
                return null;
            }

            int width = BinaryPrimitives.ReadUInt16LittleEndian(b.Slice(26, 2)) & 0x3FFF;
            int height = BinaryPrimitives.ReadUInt16LittleEndian(b.Slice(28, 2)) & 0x3FFF;
            return new ImageInfo("image/webp", width, height);
        }

        if (chunk.SequenceEqual("VP8L"u8))
        {
            // Lossless: the signature 2F, then width - 1 and height - 1 in 14 bits each.
            if (b[20] != 0x2F)
            {
                return null;
            }

            uint bits = BinaryPrimitives.ReadUInt32LittleEndian(b.Slice(21, 4));
            return new ImageInfo("image/webp", (int)(bits & 0x3FFF) + 1, (int)((bits >> 14) & 0x3FFF) + 1);
        }

        if (chunk.SequenceEqual("VP8X"u8))
        {
            // Extended: flags and reserved (4), then canvas width - 1 and height - 1 in 24 bits each.
            int width = (b[24] | (b[25] << 8) | (b[26] << 16)) + 1;
            int height = (b[27] | (b[28] << 8) | (b[29] << 16)) + 1;
            return new ImageInfo("image/webp", width, height);
        }

        return null;
    }

    private static int Clamp(uint value)
    {
        return value > int.MaxValue ? int.MaxValue : (int)value;
    }
}
