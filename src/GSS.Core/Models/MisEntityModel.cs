using System.Text.Json.Serialization;

namespace GSS.Core.Models;

/// <summary>MIS entity (a region, center, zone, ...). JSON names are MIS's wire names.</summary>
public class MisEntityModel
{
    /// <summary>Division.</summary>
    [JsonPropertyName("divId")]
    public int DivisionId { get; set; }

    /// <summary>Entity identifier.</summary>
    [JsonPropertyName("entityId")]
    public int EntityId { get; set; }

    /// <summary>Geo level of the entity.</summary>
    [JsonPropertyName("geoLevelId")]
    public int GeoLevelId { get; set; }

    /// <summary>Entity type.</summary>
    [JsonPropertyName("typeId")]
    public int EntityTypeId { get; set; }

    /// <summary>Entity name.</summary>
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;
}
