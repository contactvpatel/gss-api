using GSS.Core.Models;

namespace GSS.Business.Helpers;

/// <summary>The codes that say whether a survey owner is the primary or a secondary one.</summary>
internal static class SurveyOwnerTypes
{
    public const string Missing = "Survey owner types are not configured.";

    private const string Group = "SurveyOwnerTypeId";

    public static (int Primary, int Secondary)? Find(IReadOnlyList<SurveyCode> codes)
    {
        int? Code(string name) => codes
            .FirstOrDefault(c => c.GroupName == Group && string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase))
            ?.CodeId;

        return Code("Primary") is { } primary && Code("Secondary") is { } secondary ? (primary, secondary) : null;
    }
}
