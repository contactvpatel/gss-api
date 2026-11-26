namespace GSS.Business.DTOs;

/// <summary>
/// A position of a role, with its holder and the entities it is assigned to.
/// </summary>
public sealed record MisOwnerPositionDto
{
    /// <summary>Position identifier.</summary>
    public int PositionId { get; init; }

    /// <summary>Role of the position.</summary>
    public int RoleId { get; init; }

    /// <summary>Entity of the position.</summary>
    public int? EntityId { get; init; }

    /// <summary>Person holding the position; null when vacant.</summary>
    public int? PersonId { get; init; }

    /// <summary>Hierarchy names of the assigned entities.</summary>
    public IReadOnlyList<string> HierarchyNames { get; init; } = [];
}
