/*
 * Drops every table, stored procedure, user-defined function and user-defined type in dbo, including
 * the DbUp journal dbo.SchemaVersions, so the next API start re-runs all migrations and seeds against
 * an empty database. Views are kept: their migration scripts are guarded (IF OBJECT_ID ... IS NOT NULL)
 * and skip when they exist. System-shipped objects (is_ms_shipped = 1) are never touched.
 * Order: foreign keys, procedures, tables, functions, types. Foreign keys go first so the order of
 * tables does not matter; functions go after tables because a check constraint, default or computed
 * column can reference one; types go last because procedure and function parameters and table
 * columns can use one.
 * Set @ConfirmDatabase to the exact name of the database you mean to empty, then run it.
 * DESTRUCTIVE and not reversible: never run it against a database whose data you need.
 */
SET NOCOUNT ON;
SET XACT_ABORT ON;

DECLARE @ConfirmDatabase SYSNAME = N'gss';   -- e.g. N'gss'

IF @ConfirmDatabase IS NULL OR LOWER(@ConfirmDatabase) <> LOWER(DB_NAME())
BEGIN
    DECLARE @Message NVARCHAR(400) = CONCAT(N'Connected to database [', DB_NAME(),
        N'], but @ConfirmDatabase is [', @ConfirmDatabase, N']. Switch database (USE) or fix @ConfirmDatabase.');
    THROW 50000, @Message, 1;
END;

BEGIN TRANSACTION;

DECLARE @sql NVARCHAR(MAX) = N'';

-- 1. Foreign keys of every dbo table.
SELECT @sql += N'ALTER TABLE ' + QUOTENAME(SCHEMA_NAME(t.schema_id)) + N'.' + QUOTENAME(t.name)
             + N' DROP CONSTRAINT ' + QUOTENAME(fk.name) + N';' + CHAR(10)
FROM sys.foreign_keys AS fk
JOIN sys.tables AS t ON t.object_id = fk.parent_object_id
WHERE t.schema_id = SCHEMA_ID(N'dbo');
EXEC sys.sp_executesql @sql;

-- 2. Stored procedures (T-SQL and CLR).
SET @sql = N'';
SELECT @sql += N'DROP PROCEDURE ' + QUOTENAME(SCHEMA_NAME(schema_id)) + N'.' + QUOTENAME(name) + N';' + CHAR(10)
FROM sys.procedures
WHERE schema_id = SCHEMA_ID(N'dbo')
  AND is_ms_shipped = 0;
EXEC sys.sp_executesql @sql;

-- 3. The tables.
SET @sql = N'';
SELECT @sql += N'DROP TABLE ' + QUOTENAME(SCHEMA_NAME(schema_id)) + N'.' + QUOTENAME(name) + N';' + CHAR(10)
FROM sys.tables
WHERE schema_id = SCHEMA_ID(N'dbo')
  AND is_ms_shipped = 0;
EXEC sys.sp_executesql @sql;

-- 4. User-defined functions: scalar, inline and multi-statement table-valued, CLR and aggregates.
SET @sql = N'';
SELECT @sql += CASE WHEN type = 'AF' THEN N'DROP AGGREGATE ' ELSE N'DROP FUNCTION ' END
             + QUOTENAME(SCHEMA_NAME(schema_id)) + N'.' + QUOTENAME(name) + N';' + CHAR(10)
FROM sys.objects
WHERE schema_id = SCHEMA_ID(N'dbo')
  AND type IN ('FN', 'IF', 'TF', 'FS', 'FT', 'AF')
  AND is_ms_shipped = 0;
EXEC sys.sp_executesql @sql;

-- 5. User-defined types: table types (table-valued parameters) and alias types.
SET @sql = N'';
SELECT @sql += N'DROP TYPE ' + QUOTENAME(SCHEMA_NAME(schema_id)) + N'.' + QUOTENAME(name) + N';' + CHAR(10)
FROM sys.types
WHERE schema_id = SCHEMA_ID(N'dbo')
  AND is_user_defined = 1;
EXEC sys.sp_executesql @sql;

COMMIT TRANSACTION;

SELECT
    (SELECT COUNT(*) FROM sys.tables WHERE schema_id = SCHEMA_ID(N'dbo') AND is_ms_shipped = 0) AS RemainingTables,
    (SELECT COUNT(*) FROM sys.procedures WHERE schema_id = SCHEMA_ID(N'dbo') AND is_ms_shipped = 0) AS RemainingProcedures,
    (SELECT COUNT(*) FROM sys.objects WHERE schema_id = SCHEMA_ID(N'dbo')
        AND type IN ('FN', 'IF', 'TF', 'FS', 'FT', 'AF') AND is_ms_shipped = 0) AS RemainingFunctions,
    (SELECT COUNT(*) FROM sys.types WHERE schema_id = SCHEMA_ID(N'dbo') AND is_user_defined = 1) AS RemainingTypes;
