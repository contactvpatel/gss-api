using System.Buffers.Text;
using System.Security.Cryptography;

namespace GSS.Business.Helpers;

/// <summary>
/// The share link token: 16 random bytes written as 22 base64url characters (no padding). The database keeps only
/// the SHA-256 of the bytes, so a lookup needs no string comparison.
/// </summary>
public static class ShareLinkTokens
{
    /// <summary>Random bytes in a token.</summary>
    public const int RawLength = 16;

    /// <summary>Characters in the written token.</summary>
    public const int EncodedLength = 22;

    /// <summary>A new random token, written.</summary>
    public static string Generate() => Encode(RandomNumberGenerator.GetBytes(RawLength));

    /// <summary>Decodes a written token; false for anything but the canonical 22 base64url characters of 16 bytes.</summary>
    public static bool TryParse(string token, out byte[] raw)
    {
        raw = [];
        if (token is not { Length: EncodedLength } || !Base64Url.IsValid(token))
        {
            return false;
        }

        Span<byte> buffer = stackalloc byte[RawLength + 2];
        if (!Base64Url.TryDecodeFromChars(token, buffer, out int written) || written != RawLength)
        {
            return false;
        }

        byte[] decoded = buffer[..written].ToArray();
        // Only the canonical spelling is a token: a variant with other trailing bits would reach the same row.
        if (!string.Equals(Encode(decoded), token, StringComparison.Ordinal))
        {
            return false;
        }

        raw = decoded;
        return true;
    }

    /// <summary>The SHA-256 the database stores and looks up.</summary>
    public static byte[] Hash(byte[] raw) => SHA256.HashData(raw);

    /// <summary>Writes raw token bytes as base64url without padding.</summary>
    public static string Encode(byte[] raw) => Base64Url.EncodeToString(raw);
}
