using System.Text.Json.Serialization;

namespace GSS.Core.Models;

/// <summary>An entity a position is assigned to. JSON names are MIS's wire names.</summary>
public class MisAssignedEntityModel
{
    /// <summary>Names of the entity and those above it.</summary>
    [JsonPropertyName("hierarchyName")]
    public string? HierarchyName { get; set; }
}
