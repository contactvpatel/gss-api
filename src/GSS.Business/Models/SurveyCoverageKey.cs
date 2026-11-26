namespace GSS.Business.Models;

/// <summary>What makes a coverage row: its geo level, entity type and entity (null means every one).</summary>
public sealed record SurveyCoverageKey(int GeoLevelId, int? EntityTypeId, int? EntityId);
