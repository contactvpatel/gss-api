using GSS.Business.DTOs;
using GSS.Business.Models;

namespace GSS.Business.Helpers;

/// <summary>
/// Finds who is assigned, as the legacy app does: each position of the primary owner role in a covered entity, joined
/// by every secondary-role position one of whose hierarchy names is contained in one of the primary's. The containment
/// is plain text, so "Zone 1" is also contained in "Zone 10".
/// </summary>
public static class SurveyOwnerMatching
{
    /// <summary>The assignments the survey should have, by entity, position and person.</summary>
    public static IReadOnlyList<SurveyPlannedAssignment> Match(
        IReadOnlySet<int> entityIds,
        int primaryRoleId,
        IReadOnlyList<int> secondaryRoleIds,
        IReadOnlyList<MisOwnerPositionDto> positions)
    {
        ArgumentNullException.ThrowIfNull(entityIds);
        ArgumentNullException.ThrowIfNull(secondaryRoleIds);
        ArgumentNullException.ThrowIfNull(positions);

        var secondaryRoles = secondaryRoleIds.ToHashSet();
        // MIS may list a position once per entity it is assigned to, so its names are gathered first.
        var secondaries = positions
            .Where(p => secondaryRoles.Contains(p.RoleId))
            .GroupBy(Holder)
            .Select(group => (Holder: group.Key, Names: Names(group)))
            .OrderBy(s => s.Holder.PositionId)
            .ThenBy(s => s.Holder.PersonId)
            .ToList();

        return
        [
            .. positions
                .Where(p => p.RoleId == primaryRoleId && p.EntityId is { } entity && entityIds.Contains(entity))
                .GroupBy(p => (EntityId: p.EntityId!.Value, Holder: Holder(p)))
                .OrderBy(group => group.Key.EntityId)
                .ThenBy(group => group.Key.Holder.PositionId)
                .ThenBy(group => group.Key.Holder.PersonId)
                .Select(group =>
                {
                    var names = Names(group);
                    return new SurveyPlannedAssignment(
                        group.Key.EntityId,
                        group.Key.Holder,
                        [
                            .. secondaries
                                .Where(s => s.Names.Any(below => names.Any(
                                    name => name.Contains(below, StringComparison.Ordinal))))
                                .Select(s => s.Holder)
                        ]);
                })
        ];
    }

    private static SurveyPositionHolder Holder(MisOwnerPositionDto position)
    {
        return new SurveyPositionHolder(position.PositionId, position.PersonId);
    }

    private static string[] Names(IEnumerable<MisOwnerPositionDto> positions)
    {
        return [.. positions.SelectMany(p => p.HierarchyNames).Where(n => !string.IsNullOrWhiteSpace(n)).Distinct()];
    }
}
