/*
 * Idempotency keys for POST creates: one row per (user, Idempotency-Key) holding the first successful response, which a
 * retry with the same key and the same request replays instead of creating the resource again.
 *
 * The row is written in the same transaction as the create, so it exists exactly when the create committed. It has no
 * foreign key: the user is an SSO pid, not a row of this service. Rows older than the retention (24 hours) are ignored
 * by reads and deleted by IdempotencyCleanupHostedService; the createdat index serves that delete.
 *
 * The key compares case-sensitively (binary collation), like the request's sp_getapplock lock on it: 'abc' and
 * 'ABC' are two keys everywhere.
 *
 * Purely additive: the previous release neither reads nor writes the table. Re-runnable.
 */

IF NOT EXISTS (SELECT 1 FROM sys.objects WHERE object_id = OBJECT_ID(N'[dbo].[IdempotencyKey]') AND type IN ('U'))
BEGIN
    CREATE TABLE [dbo].[IdempotencyKey]
    (
        [userid]         INT                 NOT NULL,
        [idempotencykey] NVARCHAR(255)       COLLATE Latin1_General_100_BIN2 NOT NULL,
        [requesthash]    CHAR(64)            NOT NULL,
        [statuscode]     INT                 NOT NULL,
        [responsebody]   NVARCHAR(MAX)       NOT NULL,
        [location]       NVARCHAR(MAX)       NULL,
        [createdat]      DATETIMEOFFSET(7)   NOT NULL,
        CONSTRAINT [pk_idempotencykey] PRIMARY KEY ([userid], [idempotencykey])
    );
END;

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'idx_idempotencykey_createdat' AND object_id = OBJECT_ID(N'[dbo].[IdempotencyKey]'))
BEGIN
    CREATE INDEX [idx_idempotencykey_createdat] ON [dbo].[IdempotencyKey] ([createdat]);
END;
