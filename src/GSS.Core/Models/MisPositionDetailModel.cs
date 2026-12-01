using System.Text.Json.Serialization;

namespace GSS.Core.Models;

/// <summary>
/// A MIS position with its holder, departments and assigned entities, as <c>Position?positionId=</c> returns it.
/// </summary>
public class MisPositionDetailModel
{
    /// <summary>Position ID.</summary>
    [JsonPropertyName("positionId")]
    public int PositionId { get; set; }

    /// <summary>The position's role.</summary>
    [JsonPropertyName("roleId")]
    public int RoleId { get; set; }

    /// <summary>The holder; null when vacant.</summary>
    [JsonPropertyName("personId")]
    public int? PersonId { get; set; }

    /// <summary>Holder's first name.</summary>
    [JsonPropertyName("personFName")]
    public string? PersonFirstName { get; set; }

    /// <summary>Holder's middle name.</summary>
    [JsonPropertyName("personMName")]
    public string? PersonMiddleName { get; set; }

    /// <summary>Holder's last name.</summary>
    [JsonPropertyName("personLName")]
    public string? PersonLastName { get; set; }

    /// <summary>The position's departments.</summary>
    [JsonPropertyName("dept")]
    public List<DepartmentModel>? Departments { get; set; }

    /// <summary>The entities the position looks after.</summary>
    [JsonPropertyName("assignedEntity")]
    public List<MisEntityModel>? AssignedEntities { get; set; }
}
