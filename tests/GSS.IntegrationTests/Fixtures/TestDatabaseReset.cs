using Microsoft.Data.SqlClient;

namespace GSS.IntegrationTests.Fixtures;

/// <summary>
/// Truncates every table in the application schema, so feature tables are reset without editing a hard-coded list.
/// </summary>
internal static class TestDatabaseReset
{
    private const string Schema = "dbo";

    // Each table, whether a foreign key references it (TRUNCATE refuses those), and whether its identity was ever used
    // (reseeding a never-used identity to 0 would make its first id 0, not 1).
    private const string TableQuery = """
        SELECT t.name,
               CAST(CASE WHEN EXISTS (SELECT 1 FROM sys.foreign_keys AS fk WHERE fk.referenced_object_id = t.object_id) THEN 1 ELSE 0 END AS bit),
               CAST(CASE WHEN EXISTS (SELECT 1 FROM sys.identity_columns AS ic WHERE ic.object_id = t.object_id AND ic.last_value IS NOT NULL) THEN 1 ELSE 0 END AS bit)
        FROM sys.tables AS t
        WHERE t.schema_id = SCHEMA_ID(@schema)
          AND UPPER(t.name) <> 'SCHEMAVERSIONS'
        ORDER BY t.name
        """;

    /// <summary>
    /// Empties every <c>dbo</c> table except the journal and restarts identities. TRUNCATE where it may; a table a
    /// foreign key references is emptied with DELETE and reseeded instead (TRUNCATE refuses it), with every foreign key
    /// unchecked meanwhile so the order does not matter, then checked again. Retries on deadlock (error 1205).
    /// </summary>
    public static async Task ResetAsync(string connectionString, CancellationToken cancellationToken = default)
    {
        for (int attempt = 1; attempt <= 3; attempt++)
        {
            try
            {
                await using SqlConnection connection = new(connectionString);
                await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

                List<(string Name, bool Referenced, bool IdentityUsed)> tables = [];
                await using (SqlCommand tableCommand = new(TableQuery, connection))
                {
                    tableCommand.Parameters.AddWithValue("@schema", Schema);
                    await using SqlDataReader reader = await tableCommand.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
                    while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                    {
                        tables.Add((reader.GetString(0), reader.GetBoolean(1), reader.GetBoolean(2)));
                    }
                }

                if (tables.Count == 0)
                {
                    return;
                }

                var statements = new List<string>();
                statements.AddRange(tables.Select(t => $"ALTER TABLE {Qualified(t.Name)} NOCHECK CONSTRAINT ALL;"));
                foreach (var table in tables)
                {
                    if (!table.Referenced)
                    {
                        statements.Add($"TRUNCATE TABLE {Qualified(table.Name)};");
                    }
                    else
                    {
                        statements.Add($"DELETE FROM {Qualified(table.Name)};");
                        if (table.IdentityUsed)
                        {
                            statements.Add($"DBCC CHECKIDENT ('{Qualified(table.Name).Replace("'", "''", StringComparison.Ordinal)}', RESEED, 0) WITH NO_INFOMSGS;");
                        }
                    }
                }

                statements.AddRange(tables.Select(t => $"ALTER TABLE {Qualified(t.Name)} WITH CHECK CHECK CONSTRAINT ALL;"));
                foreach (string statement in statements)
                {
                    await using SqlCommand command = new(statement, connection);
                    await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                }

                return;
            }
            catch (SqlException ex) when (ex.Number == 1205 && attempt < 3)
            {
                await Task.Delay(100 * attempt, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private static string Qualified(string table)
    {
        return $"{Quote(Schema)}.{Quote(table)}";
    }

    private static string Quote(string identifier)
    {
        return "[" + identifier.Replace("]", "]]", StringComparison.Ordinal) + "]";
    }
}
