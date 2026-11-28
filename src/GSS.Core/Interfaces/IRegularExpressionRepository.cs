using GSS.Core.Entities;
using GSS.Core.Interfaces.Base;
using GSS.Core.Models;

namespace GSS.Core.Interfaces;

/// <summary>
/// <see cref="RegularExpression"/> data access.
/// </summary>
public interface IRegularExpressionRepository : IRepository<RegularExpression>
{
    /// <summary>True if another active regular expression has the name (<paramref name="excludeId"/>: the one being edited, 0 for a new one).</summary>
    Task<bool> NameExistsAsync(string name, int excludeId, CancellationToken cancellationToken = default);

    /// <summary>The given regular expression IDs used by at least one active survey template.</summary>
    Task<IReadOnlyList<int>> FindIdsInUseAsync(IReadOnlyList<int> regularExpressionIds, CancellationToken cancellationToken = default);

    /// <summary>The live surveys that validate a question with one of the given regular expressions, by survey name then ID.</summary>
    Task<IReadOnlyList<SurveyUsage>> GetSurveyUsagesAsync(IReadOnlyList<int> regularExpressionIds, CancellationToken cancellationToken = default);
}
