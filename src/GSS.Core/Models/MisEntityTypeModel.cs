using System.Text.Json.Serialization;

namespace GSS.Core.Models;

/// <summary>MIS entity type. JSON names are MIS's wire names.</summary>
public class MisEntityTypeModel
{
    /// <summary>Division.</summary>
    [JsonPropertyName("divId")]
    public int DivisionId { get; set; }

    /// <summary>Geo level of the type.</summary>
    [JsonPropertyName("geoLevelId")]
    public int GeoLevelId { get; set; }

    /// <summary>Entity type identifier.</summary>
    [JsonPropertyName("entityTypeId")]
    public int EntityTypeId { get; set; }

    /// <summary>Entity type name.</summary>
    [JsonPropertyName("entityType")]
    public string Name { get; set; } = string.Empty;
}
