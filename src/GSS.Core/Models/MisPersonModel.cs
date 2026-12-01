using System.Text.Json.Serialization;

namespace GSS.Core.Models;

/// <summary>
/// A MIS person's names, as <c>Person/Profile</c> returns them.
/// </summary>
public class MisPersonModel
{
    /// <summary>Person ID.</summary>
    [JsonPropertyName("personId")]
    public int PersonId { get; set; }

    /// <summary>First name.</summary>
    [JsonPropertyName("fName")]
    public string? FirstName { get; set; }

    /// <summary>Middle name.</summary>
    [JsonPropertyName("mName")]
    public string? MiddleName { get; set; }

    /// <summary>Last name.</summary>
    [JsonPropertyName("lName")]
    public string? LastName { get; set; }
}
