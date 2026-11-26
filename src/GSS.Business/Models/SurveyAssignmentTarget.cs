using GSS.Core.Entities;

namespace GSS.Business.Models;

/// <summary>
/// A survey's own side of an assignment. <c>Version</c> holds everything MIS is read for and the rows are built from,
/// so two reads can be compared.
/// </summary>
internal sealed record SurveyAssignmentSetup(
    int DepartmentId,
    int GeoLevelId,
    IReadOnlyList<SurveyPeriod> Periods,
    int PrimaryTypeId,
    int SecondaryTypeId,
    int PrimaryRoleId,
    IReadOnlyList<int> SecondaryRoleIds,
    IReadOnlyList<SurveyEntity> Coverage,
    string Version);

/// <summary>Who a survey is to be assigned to for the chosen dates, as read before the write.</summary>
internal sealed record SurveyAssignmentTarget(
    SurveyAssignmentSetup Setup,
    IReadOnlyList<DateOnly> Dates,
    IReadOnlySet<int> EntityIds,
    IReadOnlyDictionary<int, string> Names,
    int IgnoredRows,
    IReadOnlyList<SurveyPlannedAssignment> Planned);
