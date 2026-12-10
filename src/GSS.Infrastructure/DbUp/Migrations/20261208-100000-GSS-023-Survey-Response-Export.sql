/* GSS-023: background exports of a survey's responses (gap A3). One row per export a user asked for: queued, built by
   the export service on any pod (claimed by a conditional update of NextAttemptAt, which is also the lease while it
   runs), then ready with its file, or failed. Rows are deleted at ExpiresAt. A new table, so old pods and the legacy
   app never read it. */
IF OBJECT_ID(N'[dbo].[SurveyResponseExport]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[SurveyResponseExport]
    (
        [SurveyResponseExportId] int IDENTITY(1, 1) NOT NULL CONSTRAINT [PK_SurveyResponseExport] PRIMARY KEY CLUSTERED,
        [SurveyId]               int NOT NULL
            CONSTRAINT [FK_SurveyResponseExport_Survey] REFERENCES [dbo].[Survey] ([SurveyId]),
        [Format]                 nvarchar(10) NOT NULL
            CONSTRAINT [CK_SurveyResponseExport_Format] CHECK ([Format] IN (N'xlsx', N'csv')),
        [Status]                 nvarchar(20) NOT NULL
            CONSTRAINT [CK_SurveyResponseExport_Status] CHECK ([Status] IN (N'Queued', N'Running', N'Ready', N'Failed')),
        [RequestedBy]            int NOT NULL,
        [RequestedAt]            datetime2(3) NOT NULL,
        [Attempts]               int NOT NULL CONSTRAINT [DF_SurveyResponseExport_Attempts] DEFAULT (0),
        [NextAttemptAt]          datetime2(3) NOT NULL,
        [CompletedAt]            datetime2(3) NULL,
        [ResponseCount]          int NULL,
        [FileName]               nvarchar(260) NULL,
        [Content]                varbinary(max) NULL,
        [LastError]              nvarchar(400) NULL,
        [ExpiresAt]              datetime2(3) NOT NULL
    );
END;

/* A user's exports of a survey (the Exports list); also serves the foreign key to the survey. */
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_SurveyResponseExport_SurveyId_RequestedBy' AND object_id = OBJECT_ID(N'[dbo].[SurveyResponseExport]'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_SurveyResponseExport_SurveyId_RequestedBy]
        ON [dbo].[SurveyResponseExport] ([SurveyId], [RequestedBy]) INCLUDE ([Format], [Status], [ExpiresAt]);
END;

/* The export service reads the queued and running exports that are due. */
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_SurveyResponseExport_Pending' AND object_id = OBJECT_ID(N'[dbo].[SurveyResponseExport]'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_SurveyResponseExport_Pending]
        ON [dbo].[SurveyResponseExport] ([NextAttemptAt])
        WHERE [Status] IN (N'Queued', N'Running');
END;

/* The hourly cleanup deletes expired exports. */
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_SurveyResponseExport_ExpiresAt' AND object_id = OBJECT_ID(N'[dbo].[SurveyResponseExport]'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_SurveyResponseExport_ExpiresAt] ON [dbo].[SurveyResponseExport] ([ExpiresAt]);
END;
