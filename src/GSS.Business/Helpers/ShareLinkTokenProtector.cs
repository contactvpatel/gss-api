using System.Security.Cryptography;
using GSS.Business.Services.Interfaces;
using GSS.Util.Models;
using Microsoft.Extensions.Options;

namespace GSS.Business.Helpers;

/// <summary>
/// AES-256-GCM over the raw token. The cipher is nonce (12) + ciphertext + tag (16); the associated data is the link ID
/// and the key version, so a cipher copied to another row, or read with another key version, fails to open.
/// </summary>
public sealed class ShareLinkTokenProtector : IShareLinkTokenProtector
{
    private const int NonceSize = 12;
    private const int TagSize = 16;

    private readonly Dictionary<byte, byte[]> _keys;
    private readonly byte _currentVersion;

    /// <summary>Reads the keys once; the options are validated at startup.</summary>
    public ShareLinkTokenProtector(IOptions<ShareLinkOptions> options)
    {
        ShareLinkOptions value = options.Value;
        _currentVersion = value.TokenKeyVersion;
        _keys = value.TokenKeys.ToDictionary(pair => pair.Key, pair => Convert.FromBase64String(pair.Value));
    }

    /// <inheritdoc />
    public (byte[] Cipher, byte KeyVersion) Protect(int linkId, byte[] raw)
    {
        byte[] cipher = new byte[NonceSize + raw.Length + TagSize];
        Span<byte> nonce = cipher.AsSpan(0, NonceSize);
        RandomNumberGenerator.Fill(nonce);

        using var aes = new AesGcm(_keys[_currentVersion], TagSize);
        aes.Encrypt(nonce, raw, cipher.AsSpan(NonceSize, raw.Length), cipher.AsSpan(NonceSize + raw.Length, TagSize),
            AssociatedData(linkId, _currentVersion));
        return (cipher, _currentVersion);
    }

    /// <inheritdoc />
    public string? Reveal(int linkId, byte[] cipher, byte keyVersion)
    {
        if (!_keys.TryGetValue(keyVersion, out byte[]? key) || cipher.Length != NonceSize + ShareLinkTokens.RawLength + TagSize)
        {
            return null;
        }

        byte[] raw = new byte[ShareLinkTokens.RawLength];
        try
        {
            using var aes = new AesGcm(key, TagSize);
            aes.Decrypt(cipher.AsSpan(0, NonceSize), cipher.AsSpan(NonceSize, raw.Length),
                cipher.AsSpan(NonceSize + raw.Length, TagSize), raw, AssociatedData(linkId, keyVersion));
        }
        catch (CryptographicException)
        {
            // A wrong key, link or tampered cipher: the URL cannot be shown, which callers treat as "not recoverable".
            return null;
        }

        return ShareLinkTokens.Encode(raw);
    }

    /// <inheritdoc />
    public bool NeedsRotation(byte keyVersion) => keyVersion != _currentVersion;

    private static byte[] AssociatedData(int linkId, byte keyVersion)
    {
        byte[] data = new byte[sizeof(int) + 1];
        BitConverter.TryWriteBytes(data, linkId);
        data[^1] = keyVersion;
        return data;
    }
}
