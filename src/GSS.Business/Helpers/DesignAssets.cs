using System.Text.Json;
using GSS.Core.Interfaces;

namespace GSS.Business.Helpers;

/// <summary>The images design tokens reference.</summary>
internal static class DesignAssets
{
    /// <summary>
    /// Why the tokens can't be stored for the department: an image that does not exist or is another department's.
    /// Null when every image is the department's.
    /// </summary>
    public static async Task<string?> FindMissingAsync(
        IDesignAssetRepository repository,
        IReadOnlyDictionary<string, JsonElement> tokens,
        int departmentId,
        CancellationToken cancellationToken)
    {
        var ids = SurveyThemeTokens.AssetIds(tokens);
        if (ids.Count == 0)
        {
            return null;
        }

        var found = await repository.FindInDepartmentAsync(ids, departmentId, cancellationToken).ConfigureAwait(false);
        int[] missing = [.. ids.Except(found)];
        return missing.Length == 0
            ? null
            : $"{(missing.Length == 1 ? "Image" : "Images")} {string.Join(", ", missing)} {(missing.Length == 1 ? "does" : "do")} not exist in the department.";
    }
}
