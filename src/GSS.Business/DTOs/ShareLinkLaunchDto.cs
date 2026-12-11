namespace GSS.Business.DTOs;

/// <summary>
/// A survey opened through a share link: the key its form, answers and images are reached by.
/// </summary>
public sealed record ShareLinkLaunchDto
{
    /// <summary>The opened survey's key.</summary>
    public Guid LaunchKey { get; init; }

    /// <summary>When the opened survey runs out (UTC); open the link again after that.</summary>
    public DateTime ExpiresAt { get; init; }

    /// <summary>True when the signed-in person already answered the survey: the form shows those answers and a save changes them.</summary>
    public bool HasResponse { get; init; }
}
