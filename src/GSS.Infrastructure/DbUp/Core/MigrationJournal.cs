namespace GSS.Infrastructure.DbUp.Core;

/// <summary>
/// Where DbUp records applied scripts: <c>dbo.SchemaVersions</c>, next to the application tables, which also live in
/// <c>dbo</c> (GSS creates no schema of its own). The database belongs to this service: another service sharing it
/// would share this journal and lock. The migration lock resource keeps its original casing for rolling-deploy safety.
/// </summary>
public static class MigrationJournal
{
    /// <summary>The schema of the journal and of every application table.</summary>
    public const string Schema = "dbo";

    /// <summary>DbUp's journal table name.</summary>
    public const string Table = "SchemaVersions";

    /// <summary><c>schema.table</c>.</summary>
    public const string QualifiedName = "[" + Schema + "].[" + Table + "]";

    /// <summary>
    /// The <c>sp_getapplock</c> resource of the migration lock (<see cref="MigrationLock"/>). Its legacy casing is
    /// intentionally stable: a changed name would let an old and a new version migrate at once.
    /// </summary>
    public const string LockResource = "dbup-migrations:dbo.SchemaVersions";
}
