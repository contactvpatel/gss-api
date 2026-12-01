/* GSS-014: survey launches and the completion outbox.
   dbo.SurveyLaunch holds the context of one opening of a survey for a respondent: who answers, for which event,
   occurrence, person and application, and whether answers may be saved. The respondent's page knows only the
   opaque LaunchKey; the save takes the context from the row, never from the request. Source LegacyUrl is a launch
   made from an old EMS/ERS survey URL (anonymous, like the old MVC page); HostApi is reserved for launches a host
   API asks for. Rows run out at ExpiresAt and are deleted by a hosted service.
   dbo.SurveyCompletionOutbox holds the EventSurveyCompletion request owed to a host for each saved response, written
   in the save's transaction and delivered (and retried) after it commits.
   New tables, so old pods never read them. */
IF OBJECT_ID(N'[dbo].[SurveyLaunch]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[SurveyLaunch]
    (
        [SurveyLaunchId]     int IDENTITY(1, 1) NOT NULL CONSTRAINT [PK_SurveyLaunch] PRIMARY KEY CLUSTERED,
        [LaunchKey]          uniqueidentifier NOT NULL,
        [Source]             nvarchar(20) NOT NULL CONSTRAINT [CK_SurveyLaunch_Source] CHECK ([Source] IN (N'LegacyUrl', N'HostApi')),
        [SurveyId]           int NOT NULL CONSTRAINT [FK_SurveyLaunch_Survey] REFERENCES [dbo].[Survey] ([SurveyId]),
        [ApplicationId]      uniqueidentifier NOT NULL,
        [UserId]             int NOT NULL,
        [RoleId]             int NULL,
        [PositionId]         int NULL,
        [EventId]            int NULL,
        [EntityId]           int NULL,
        [GeoLevelId]         int NULL,
        [DepartmentId]       int NULL,
        [SurveyOccurrenceId] int NULL,
        [PersonId]           int NULL,
        [PersonEntityId]     int NULL,
        [Mode]               nvarchar(10) NOT NULL CONSTRAINT [CK_SurveyLaunch_Mode] CHECK ([Mode] IN (N'Respond', N'View')),
        [HostTheme]          nvarchar(50) NULL,
        [PrefillJson]        nvarchar(max) NULL CONSTRAINT [CK_SurveyLaunch_PrefillJson] CHECK ([PrefillJson] IS NULL OR ISJSON([PrefillJson]) = 1),
        [Created]            datetime2(3) NOT NULL,
        [ExpiresAt]          datetime2(3) NOT NULL
    );
END;

/* The page finds its launch by key. */
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_SurveyLaunch_LaunchKey' AND object_id = OBJECT_ID(N'[dbo].[SurveyLaunch]'))
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [UX_SurveyLaunch_LaunchKey] ON [dbo].[SurveyLaunch] ([LaunchKey]);
END;

/* Serves the foreign key to the survey. */
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_SurveyLaunch_SurveyId' AND object_id = OBJECT_ID(N'[dbo].[SurveyLaunch]'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_SurveyLaunch_SurveyId] ON [dbo].[SurveyLaunch] ([SurveyId]);
END;

/* The cleanup deletes run-out launches oldest first. */
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_SurveyLaunch_ExpiresAt' AND object_id = OBJECT_ID(N'[dbo].[SurveyLaunch]'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_SurveyLaunch_ExpiresAt] ON [dbo].[SurveyLaunch] ([ExpiresAt]);
END;

IF OBJECT_ID(N'[dbo].[SurveyCompletionOutbox]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[SurveyCompletionOutbox]
    (
        [SurveyCompletionOutboxId] int IDENTITY(1, 1) NOT NULL CONSTRAINT [PK_SurveyCompletionOutbox] PRIMARY KEY CLUSTERED,
        [SurveyResponseId]         int NOT NULL CONSTRAINT [FK_SurveyCompletionOutbox_SurveyResponse] REFERENCES [dbo].[SurveyResponse] ([SurveyResponseId]),
        [ApplicationId]            uniqueidentifier NOT NULL,
        [PayloadJson]              nvarchar(max) NOT NULL CONSTRAINT [CK_SurveyCompletionOutbox_PayloadJson] CHECK (ISJSON([PayloadJson]) = 1),
        [Attempts]                 int NOT NULL CONSTRAINT [DF_SurveyCompletionOutbox_Attempts] DEFAULT (0),
        [NextAttemptAt]            datetime2(3) NOT NULL,
        [DeliveredAt]              datetime2(3) NULL,
        [FailedAt]                 datetime2(3) NULL,
        [LastError]                nvarchar(1000) NULL,
        [Created]                  datetime2(3) NOT NULL
    );
END;

/* Serves the foreign key to the response. */
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_SurveyCompletionOutbox_SurveyResponseId' AND object_id = OBJECT_ID(N'[dbo].[SurveyCompletionOutbox]'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_SurveyCompletionOutbox_SurveyResponseId] ON [dbo].[SurveyCompletionOutbox] ([SurveyResponseId]);
END;

/* The delivery service reads the pending rows that are due. */
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_SurveyCompletionOutbox_Pending' AND object_id = OBJECT_ID(N'[dbo].[SurveyCompletionOutbox]'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_SurveyCompletionOutbox_Pending]
        ON [dbo].[SurveyCompletionOutbox] ([NextAttemptAt])
        WHERE [DeliveredAt] IS NULL AND [FailedAt] IS NULL;
END;
