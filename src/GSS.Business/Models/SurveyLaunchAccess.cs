using GSS.Core.Models;

namespace GSS.Business.Models;

/// <summary>
/// Which launches a caller may use: those of one source and, when <see cref="UserId"/> is set, minted for that user.
/// Any other launch is answered as not found.
/// </summary>
/// <param name="Source">The launch source the caller's endpoints serve (<see cref="SurveyLaunchSources"/>).</param>
/// <param name="UserId">The signed-in user a launch must belong to; null when the launch itself is the credential.</param>
public sealed record SurveyLaunchAccess(string Source, int? UserId = null)
{
    /// <summary>True when the caller may use the launch.</summary>
    public bool Allows(SurveyLaunchRecord launch)
    {
        ArgumentNullException.ThrowIfNull(launch);
        return launch.Source == Source && (UserId is null || launch.UserId == UserId);
    }
}
