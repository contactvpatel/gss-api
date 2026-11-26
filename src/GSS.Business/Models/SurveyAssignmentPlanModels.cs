namespace GSS.Business.Models;

/// <summary>A position and the person holding it (null when vacant).</summary>
public sealed record SurveyPositionHolder(int PositionId, int? PersonId);

/// <summary>An assignment a survey should have: the entity, its primary owner and the further owners.</summary>
public sealed record SurveyPlannedAssignment(
    int EntityId, SurveyPositionHolder Primary, IReadOnlyList<SurveyPositionHolder> Secondaries);

/// <summary>
/// What a planned assignment still needs: the stored assignment's ID (null when it has to be added), the owners and
/// dates to add, and how many of the dates are already stored.
/// </summary>
public sealed record SurveyAssignmentChange(
    SurveyPlannedAssignment Planned,
    int? SurveyAssignmentId,
    IReadOnlyList<SurveyPositionHolder> NewOwners,
    IReadOnlyList<DateOnly> NewDates,
    int ExistingDates);
