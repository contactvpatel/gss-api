using System.ComponentModel.DataAnnotations;

namespace GSS.Infrastructure.DbUp.Core;

/// <summary>DbUp migration settings, section <c>DatabaseMigration</c>.</summary>
public class DatabaseMigrationOptions
{
    /// <summary>Configuration section.</summary>
    public const string SectionName = "DatabaseMigration";

    /// <summary>Whether migrations and seeds run at startup.</summary>
    public bool Enabled { get; set; } = false;

    /// <summary>
    /// Override for the migration lock's <c>sp_getapplock</c> resource. Leave unset: it is derived from the journal
    /// identity (<see cref="MigrationJournal.LockResource"/>), so each service gets its own.
    /// </summary>
    [MaxLength(255)]
    public string? MigrationLockResource { get; set; }

    /// <summary>
    /// How long an instance waits for another instance's migration lock before startup fails. During a rolling deploy
    /// one pod migrates and the others wait here, so it must cover the longest migration (scripts may run up to 10
    /// minutes each); the startup probe must allow at least this long.
    /// </summary>
    [Range(1, 3600)]
    public int AdvisoryLockTimeoutSeconds { get; set; } = 600;

    /// <summary>
    /// Lock timeout for migration and seed statements (<c>SET LOCK_TIMEOUT</c>): how long one waits for a table lock
    /// before it fails with error 1222. Short, so DDL behind a running query fails fast instead of making every new
    /// query queue behind it during a rolling deploy. 0 waits forever (not recommended).
    /// </summary>
    [Range(0, 600)]
    public int LockTimeoutSeconds { get; set; } = 5;

    /// <summary>
    /// Attempts at a script that hit <see cref="LockTimeoutSeconds"/> (a few seconds apart) before startup fails. The
    /// failed script rolled back; a <c>-NoTransaction</c> script must be re-runnable (every script is).
    /// </summary>
    [Range(1, 10)]
    public int LockTimeoutAttempts { get; set; } = 3;
}
