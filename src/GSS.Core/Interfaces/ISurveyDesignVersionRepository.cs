using GSS.Core.Entities;
using GSS.Core.Interfaces.Base;

namespace GSS.Core.Interfaces;

/// <summary>
/// <see cref="SurveyDesignVersion"/> data access.
/// </summary>
public interface ISurveyDesignVersionRepository : IRepository<SurveyDesignVersion>
{
    /// <summary>The survey's newest versions, newest first, at most <paramref name="limit"/>.</summary>
    Task<IReadOnlyList<SurveyDesignVersion>> GetLatestAsync(
        int surveyId, int limit, CancellationToken cancellationToken = default);
}
