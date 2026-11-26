using System.Text.Json.Serialization;

namespace GSS.Core.Models;

/// <summary>MIS geo level. JSON names are MIS's wire names.</summary>
public class MisGeoLevelModel
{
    /// <summary>Division.</summary>
    [JsonPropertyName("divId")]
    public int DivisionId { get; set; }

    /// <summary>Geo level identifier.</summary>
    [JsonPropertyName("geoLevelId")]
    public int GeoLevelId { get; set; }

    /// <summary>Geo level name.</summary>
    [JsonPropertyName("geoLevel")]
    public string Name { get; set; } = string.Empty;
}
