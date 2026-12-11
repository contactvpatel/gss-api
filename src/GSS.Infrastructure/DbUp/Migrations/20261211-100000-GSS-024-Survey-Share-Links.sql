/* GSS-024: survey share links. dbo.SurveyShareLink holds one link a manager made for a survey: its random token (only the
   SHA-256 hash for lookup and the AES-GCM cipher for showing the URL again, never the token itself), its access mode
   (Sso or Public), window, response cap and revocation. Its ApplicationId marks every launch and response of the link.
   Expand-only: a new table, two guarded changes to dbo.SurveyLaunch (wider Source check, nullable ConsumedAt used to
   accept a public launch once) and one index on dbo.SurveyResponse, so old pods and the legacy app keep working. */
IF OBJECT_ID(N'[dbo].[SurveyShareLink]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[SurveyShareLink]
    (
        [SurveyShareLinkId] int IDENTITY(1, 1) NOT NULL CONSTRAINT [PK_SurveyShareLink] PRIMARY KEY CLUSTERED,
        [SurveyId]          int NOT NULL CONSTRAINT [FK_SurveyShareLink_Survey] REFERENCES [dbo].[Survey] ([SurveyId]),
        [ApplicationId]     uniqueidentifier NOT NULL,
        [TokenHash]         binary(32) NOT NULL,
        [TokenCipher]       varbinary(64) NOT NULL,
        [TokenKeyVersion]   tinyint NOT NULL,
        [AccessMode]        nvarchar(10) NOT NULL CONSTRAINT [CK_SurveyShareLink_AccessMode] CHECK ([AccessMode] IN (N'Sso', N'Public')),
        [Label]             nvarchar(100) NOT NULL,
        [OpensAt]           datetime2(3) NULL,
        [ClosesAt]          datetime2(3) NULL,
        [MaxResponses]      int NULL CONSTRAINT [CK_SurveyShareLink_MaxResponses] CHECK ([MaxResponses] IS NULL OR [MaxResponses] >= 1),
        [IsActive]          bit NOT NULL,
        [IsDeleted]         bit NOT NULL,
        [Created]           datetime2(3) NOT NULL,
        [CreatedBy]         int NOT NULL,
        [LastUpdated]       datetime2(3) NOT NULL,
        [LastUpdatedBy]     int NOT NULL
    );
END;

/* Every respondent request finds its link by token hash. */
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_SurveyShareLink_TokenHash' AND object_id = OBJECT_ID(N'[dbo].[SurveyShareLink]'))
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [UX_SurveyShareLink_TokenHash] ON [dbo].[SurveyShareLink] ([TokenHash]);
END;

/* A save finds its link by the ApplicationId on the launch. */
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_SurveyShareLink_ApplicationId' AND object_id = OBJECT_ID(N'[dbo].[SurveyShareLink]'))
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [UX_SurveyShareLink_ApplicationId] ON [dbo].[SurveyShareLink] ([ApplicationId]);
END;

/* A survey's links (the manager list); also serves the foreign key to the survey. */
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_SurveyShareLink_SurveyId' AND object_id = OBJECT_ID(N'[dbo].[SurveyShareLink]'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_SurveyShareLink_SurveyId] ON [dbo].[SurveyShareLink] ([SurveyId]);
END;

/* The key rotation pass reads the links not yet encrypted with the current key. */
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_SurveyShareLink_TokenKeyVersion' AND object_id = OBJECT_ID(N'[dbo].[SurveyShareLink]'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_SurveyShareLink_TokenKeyVersion] ON [dbo].[SurveyShareLink] ([TokenKeyVersion])
        WHERE [IsDeleted] = 0;
END;

/* A launch made through a share link has Source PublicLink or SsoLink. Widen the check, once. */
IF EXISTS (SELECT 1 FROM sys.check_constraints
           WHERE name = N'CK_SurveyLaunch_Source' AND parent_object_id = OBJECT_ID(N'[dbo].[SurveyLaunch]')
             AND definition NOT LIKE N'%PublicLink%')
BEGIN
    ALTER TABLE [dbo].[SurveyLaunch] DROP CONSTRAINT [CK_SurveyLaunch_Source];
END;

IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_SurveyLaunch_Source' AND parent_object_id = OBJECT_ID(N'[dbo].[SurveyLaunch]'))
BEGIN
    ALTER TABLE [dbo].[SurveyLaunch] WITH CHECK ADD CONSTRAINT [CK_SurveyLaunch_Source]
        CHECK ([Source] IN (N'LegacyUrl', N'HostApi', N'PublicLink', N'SsoLink'));
END;

/* When a public launch saved its one response (UTC); null until then. Old pods list explicit columns and ignore it. */
IF COL_LENGTH(N'[dbo].[SurveyLaunch]', N'ConsumedAt') IS NULL
BEGIN
    ALTER TABLE [dbo].[SurveyLaunch] ADD [ConsumedAt] datetime2(3) NULL;
END;

/* Link queries: "my response" (SurveyId, the survey's link GUIDs, CreatedBy) and the per-link count (SurveyId, link). */
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_SurveyResponse_SurveyId_ApplicationId_CreatedBy' AND object_id = OBJECT_ID(N'[dbo].[SurveyResponse]'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_SurveyResponse_SurveyId_ApplicationId_CreatedBy]
        ON [dbo].[SurveyResponse] ([SurveyId], [ApplicationId], [CreatedBy])
        WHERE [IsDeleted] = 0;
END;
