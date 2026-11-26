namespace GSS.Business.Models;

/// <summary>Entities still to be asked of MIS: those below the parents, of one type when given.</summary>
public sealed record SurveyChildQuery(int? EntityTypeId, IReadOnlyList<int> ParentIds);

/// <summary>
/// What a survey's coverage rows stand for: entities named by the rows themselves, children to ask MIS for, and how
/// many rows cover nothing.
/// </summary>
public sealed record SurveyCoveragePlan(
    IReadOnlySet<int> EntityIds, IReadOnlyList<SurveyChildQuery> ChildQueries, int IgnoredRows);
