using System.Text.Json.Serialization;

namespace GSS.Core.Models;

/// <summary>A position of a role with its holder and entities. JSON names are MIS's wire names.</summary>
public class MisOwnerPositionModel
{
    /// <summary>Position identifier.</summary>
    [JsonPropertyName("positionId")]
    public int PositionId { get; set; }

    /// <summary>Role of the position.</summary>
    [JsonPropertyName("roleId")]
    public int RoleId { get; set; }

    /// <summary>Entity of the position.</summary>
    [JsonPropertyName("entityId")]
    public int? EntityId { get; set; }

    /// <summary>Person holding the position; null when vacant.</summary>
    [JsonPropertyName("personId")]
    public int? PersonId { get; set; }

    /// <summary>Entities the position is assigned to.</summary>
    [JsonPropertyName("assignedEntity")]
    public List<MisAssignedEntityModel>? AssignedEntities { get; set; }
}
