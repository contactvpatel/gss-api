namespace GSS.Business.Services.Interfaces;

/// <summary>Encrypts share link tokens at rest so the database alone cannot open any link.</summary>
public interface IShareLinkTokenProtector
{
    /// <summary>Encrypts the raw token with the current key, bound to the link ID and key version.</summary>
    (byte[] Cipher, byte KeyVersion) Protect(int linkId, byte[] raw);

    /// <summary>The written token, or null when the key is gone or the cipher does not belong to this link.</summary>
    string? Reveal(int linkId, byte[] cipher, byte keyVersion);

    /// <summary>True when a row written with this key version should be re-encrypted with the current key.</summary>
    bool NeedsRotation(byte keyVersion);
}
