using GSS.Business.DTOs;
using GSS.Business.Models;
using GSS.Core.Entities;

namespace GSS.Business.Helpers;

/// <summary>
/// Compares the assignments a survey should have with the stored ones. Rows are only ever added, as in the legacy app:
/// an assignment is matched by entity, position and person, its owners by position and person, and its dates by end date.
/// </summary>
public static class SurveyAssignmentPlan
{
    /// <summary>What each planned assignment still needs.</summary>
    public static IReadOnlyList<SurveyAssignmentChange> Compare(
        IReadOnlyList<SurveyPlannedAssignment> planned,
        IReadOnlyList<DateOnly> dates,
        IReadOnlyList<SurveyAssignment> assignments,
        IReadOnlyList<SurveyAssignmentOwner> owners,
        IReadOnlyList<SurveyOccurrence> occurrences)
    {
        ArgumentNullException.ThrowIfNull(planned);
        ArgumentNullException.ThrowIfNull(dates);
        ArgumentNullException.ThrowIfNull(assignments);
        ArgumentNullException.ThrowIfNull(owners);
        ArgumentNullException.ThrowIfNull(occurrences);

        // The legacy data may hold an assignment twice; the oldest one is used.
        var stored = assignments
            .GroupBy(a => (a.EntityId, a.PositionId, a.PersonId))
            .ToDictionary(group => group.Key, group => group.Min(a => a.Id));
        var storedOwners = owners
            .Select(o => (o.SurveyAssignmentId, new SurveyPositionHolder(o.PositionId, o.PersonId)))
            .ToHashSet();
        var storedDates = occurrences
            .Select(o => (o.SurveyAssignmentId, DateOnly.FromDateTime(o.SurveyEndDate)))
            .ToHashSet();

        return
        [
            .. planned.Select(plan =>
            {
                if (!stored.TryGetValue((plan.EntityId, plan.Primary.PositionId, plan.Primary.PersonId), out int id))
                {
                    return new SurveyAssignmentChange(plan, null, plan.Secondaries, dates, 0);
                }

                DateOnly[] missing = [.. dates.Where(date => !storedDates.Contains((id, date)))];
                return new SurveyAssignmentChange(
                    plan,
                    id,
                    [.. plan.Secondaries.Where(holder => !storedOwners.Contains((id, holder)))],
                    missing,
                    dates.Count - missing.Length);
            })
        ];
    }

    /// <summary>The counts of the changes, in total and for every covered entity.</summary>
    public static SurveyAssignmentSummaryDto Summarize(
        IReadOnlyList<DateOnly> dates,
        IReadOnlySet<int> entityIds,
        IReadOnlyDictionary<int, string> names,
        int ignoredRows,
        IReadOnlyList<SurveyAssignmentChange> changes)
    {
        ArgumentNullException.ThrowIfNull(dates);
        ArgumentNullException.ThrowIfNull(entityIds);
        ArgumentNullException.ThrowIfNull(names);
        ArgumentNullException.ThrowIfNull(changes);

        var byEntity = changes.ToLookup(c => c.Planned.EntityId);
        SurveyAssignmentEntityDto[] entities =
        [
            .. entityIds
                .Select(id =>
                {
                    var own = byEntity[id].ToList();
                    return new SurveyAssignmentEntityDto
                    {
                        EntityId = id,
                        Name = names.GetValueOrDefault(id),
                        PrimaryPositionCount = own.Count,
                        VacantPositionCount = own.Count(c => c.Planned.Primary.PersonId is null),
                        SecondaryOwnerCount = own.SelectMany(c => c.Planned.Secondaries).Distinct().Count(),
                        NewOccurrenceCount = own.Sum(c => c.NewDates.Count),
                        ExistingOccurrenceCount = own.Sum(c => c.ExistingDates)
                    };
                })
                .OrderBy(e => e.Name is null)
                .ThenBy(e => e.Name, StringComparer.Ordinal)
                .ThenBy(e => e.EntityId)
        ];

        return new SurveyAssignmentSummaryDto
        {
            Dates = dates,
            CoveredEntityCount = entities.Length,
            AssignableEntityCount = entities.Count(e => e.PrimaryPositionCount > 0),
            PrimaryPositionCount = entities.Sum(e => e.PrimaryPositionCount),
            VacantPositionCount = entities.Sum(e => e.VacantPositionCount),
            NewAssignmentCount = changes.Count(c => c.SurveyAssignmentId is null),
            NewOwnerCount = changes.Sum(c => c.NewOwners.Count),
            NewOccurrenceCount = entities.Sum(e => e.NewOccurrenceCount),
            ExistingOccurrenceCount = entities.Sum(e => e.ExistingOccurrenceCount),
            IgnoredCoverageRowCount = ignoredRows,
            Entities = entities
        };
    }
}
