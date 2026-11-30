/* GSS-013: survey design history. dbo.SurveyDesignVersion holds one row per design save from the Design step: the
   theme, the overrides and the thank-you page without its translations (the Languages step sets those). Rows are only
   added, newest last. A new table, so old pods never read it. */
IF OBJECT_ID(N'[dbo].[SurveyDesignVersion]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[SurveyDesignVersion]
    (
        [SurveyDesignVersionId] int IDENTITY(1, 1) NOT NULL CONSTRAINT [PK_SurveyDesignVersion] PRIMARY KEY CLUSTERED,
        [SurveyId]              int NOT NULL CONSTRAINT [FK_SurveyDesignVersion_Survey] REFERENCES [dbo].[Survey] ([SurveyId]),
        [SurveyThemeId]         int NULL CONSTRAINT [FK_SurveyDesignVersion_SurveyTheme] REFERENCES [dbo].[SurveyTheme] ([SurveyThemeId]),
        [OverridesJson]         nvarchar(max) NOT NULL CONSTRAINT [CK_SurveyDesignVersion_OverridesJson] CHECK (ISJSON([OverridesJson]) = 1),
        [ThankYouJson]          nvarchar(max) NOT NULL CONSTRAINT [CK_SurveyDesignVersion_ThankYouJson] CHECK (ISJSON([ThankYouJson]) = 1),
        [IsDeleted]             bit NOT NULL,
        [Created]               datetime2(3) NOT NULL,
        [CreatedBy]             int NOT NULL,
        [LastUpdated]           datetime2(3) NOT NULL,
        [LastUpdatedBy]         int NOT NULL
    );
END;

/* A survey's versions, newest first; also serves the foreign key to the survey. */
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_SurveyDesignVersion_SurveyId' AND object_id = OBJECT_ID(N'[dbo].[SurveyDesignVersion]'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_SurveyDesignVersion_SurveyId]
        ON [dbo].[SurveyDesignVersion] ([SurveyId], [SurveyDesignVersionId] DESC)
        WHERE [IsDeleted] = 0;
END;

/* Unfiltered, so the foreign key check on a theme delete never scans. */
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_SurveyDesignVersion_SurveyThemeId' AND object_id = OBJECT_ID(N'[dbo].[SurveyDesignVersion]'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_SurveyDesignVersion_SurveyThemeId] ON [dbo].[SurveyDesignVersion] ([SurveyThemeId]);
END;
