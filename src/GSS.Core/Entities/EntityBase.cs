namespace GSS.Core.Entities;

/// <summary>
/// Base of every entity. Property names match the legacy GSS audit columns (<c>IsDeleted</c>, <c>Created</c>,
/// <c>CreatedBy</c>, <c>LastUpdated</c>, <c>LastUpdatedBy</c>), so a table's SELECT needs no aliasing for them.
/// Each table names its own identity column (<c>SurveyId</c>, <c>QuestionId</c>), so the entity declares that
/// property and maps <see cref="Id"/>, the key the generic repository and service code use, onto it.
/// </summary>
public abstract class EntityBase
{
    /// <summary>The entity's own identity property (e.g. <c>public override int Id { get => SurveyId; set => SurveyId = value; }</c>).</summary>
    public abstract int Id { get; set; }

    public DateTime Created { get; set; }
    public DateTime LastUpdated { get; set; }
    public bool IsDeleted { get; set; }
    public int CreatedBy { get; set; }
    public int LastUpdatedBy { get; set; }
}
