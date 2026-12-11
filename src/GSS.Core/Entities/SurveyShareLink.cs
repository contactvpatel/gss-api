namespace GSS.Core.Entities;

/// <summary>
/// A link a manager made for a survey (<c>dbo.SurveyShareLink</c>). The token is never stored: only its SHA-256 hash
/// (lookup) and its AES-GCM cipher (showing the URL again to managers).
/// </summary>
public class SurveyShareLink : EntityBase
{
    /// <summary>Identity column.</summary>
    public int SurveyShareLinkId { get; set; }

    /// <inheritdoc />
    public override int Id
    {
        get => SurveyShareLinkId;
        set => SurveyShareLinkId = value;
    }

    /// <summary>The survey the link opens.</summary>
    public int SurveyId { get; set; }

    /// <summary>Marks every launch and response of the link; set once by the server, never shown in a URL.</summary>
    public Guid ApplicationId { get; set; }

    /// <summary>SHA-256 of the token's 16 raw bytes (32 bytes).</summary>
    public byte[] TokenHash { get; set; } = [];

    /// <summary>The token encrypted with AES-256-GCM (nonce, ciphertext, tag).</summary>
    public byte[] TokenCipher { get; set; } = [];

    /// <summary>Which configured key encrypted <see cref="TokenCipher"/>.</summary>
    public byte TokenKeyVersion { get; set; }

    /// <summary><see cref="ShareLinkAccessModes"/>; fixed when the link is made.</summary>
    public string AccessMode { get; set; } = ShareLinkAccessModes.Sso;

    /// <summary>Name for managers, for example "Hall entrance poster".</summary>
    public string Label { get; set; } = string.Empty;

    /// <summary>New responses are accepted from this time (UTC); null for no start.</summary>
    public DateTime? OpensAt { get; set; }

    /// <summary>New responses are accepted until this time (UTC); null for no end.</summary>
    public DateTime? ClosesAt { get; set; }

    /// <summary>Cap on the link's responses; null for none.</summary>
    public int? MaxResponses { get; set; }

    /// <summary>False when the link is revoked: nothing opens through it.</summary>
    public bool IsActive { get; set; } = true;
}

/// <summary>Values of <see cref="SurveyShareLink.AccessMode"/>.</summary>
public static class ShareLinkAccessModes
{
    /// <summary>Respondents sign in with SSO.</summary>
    public const string Sso = "Sso";

    /// <summary>Anyone with the link answers, after a CAPTCHA.</summary>
    public const string Public = "Public";
}
