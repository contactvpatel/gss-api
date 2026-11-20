using System.Globalization;
using DbUp.Engine;

namespace GSS.Infrastructure.DbUp.Core;

/// <summary>
/// Runs every migration and seed script with <c>SET LOCK_TIMEOUT</c>, so DDL waiting behind a running query fails
/// after a few seconds (error 1222, retried by the migration filter) instead of making every new query queue behind it
/// during a rolling deploy. The setting is its own batch (<c>GO</c>), so a script may still start with a statement
/// that must be first in its batch (<c>CREATE PROCEDURE</c>, <c>CREATE VIEW</c>).
/// </summary>
public sealed class LockTimeoutPreprocessor(int lockTimeoutSeconds) : IScriptPreprocessor
{
    /// <summary>The batch prepended to every script; 0 seconds waits forever (-1).</summary>
    public string Header { get; } = string.Create(
        CultureInfo.InvariantCulture,
        $"SET LOCK_TIMEOUT {(lockTimeoutSeconds <= 0 ? -1 : lockTimeoutSeconds * 1000)};\r\nGO\r\n");

    /// <inheritdoc />
    public string Process(string contents)
    {
        return Header + contents;
    }
}
