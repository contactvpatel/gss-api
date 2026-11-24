/*
 * Drops every table in dbo, including the DbUp journal dbo.SchemaVersions, so the next API start
 * re-runs all migrations and seeds against an empty database. Views, functions and procedures are
 * kept: their migration scripts are guarded (IF OBJECT_ID ... IS NOT NULL) and skip when they exist.
 * Foreign keys are dropped first, so the order of tables does not matter.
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

-- 2. The tables.
SET @sql = N'';
SELECT @sql += N'DROP TABLE ' + QUOTENAME(SCHEMA_NAME(schema_id)) + N'.' + QUOTENAME(name) + N';' + CHAR(10)
FROM sys.tables
WHERE schema_id = SCHEMA_ID(N'dbo');
EXEC sys.sp_executesql @sql;

COMMIT TRANSACTION;

SELECT COUNT(*) AS RemainingTables FROM sys.tables WHERE schema_id = SCHEMA_ID(N'dbo');
