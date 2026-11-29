/* GSS-011: survey design. dbo.SurveyTheme holds the GSS and department themes; dbo.SurveyDesign holds one survey's
   theme, the tokens it overrides and its thank-you page. Both are new, so old pods never read them. Tokens are JSON
   objects of token path to value; the built-in GSS default theme lives in code, not in a row. */
IF OBJECT_ID(N'[dbo].[SurveyTheme]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[SurveyTheme]
    (
        [SurveyThemeId]   int IDENTITY(1, 1) NOT NULL CONSTRAINT [PK_SurveyTheme] PRIMARY KEY CLUSTERED,
        [DepartmentId]    int NULL,
        [Name]            nvarchar(100) NOT NULL,
        [TokensJson]      nvarchar(max) NOT NULL CONSTRAINT [CK_SurveyTheme_TokensJson] CHECK (ISJSON([TokensJson]) = 1),
        [LockedPathsJson] nvarchar(max) NOT NULL CONSTRAINT [CK_SurveyTheme_LockedPathsJson] CHECK (ISJSON([LockedPathsJson]) = 1),
        [Version]         int NOT NULL CONSTRAINT [DF_SurveyTheme_Version] DEFAULT (1),
        [IsDeleted]       bit NOT NULL,
        [Created]         datetime2(3) NOT NULL,
        [CreatedBy]       int NOT NULL,
        [LastUpdated]     datetime2(3) NOT NULL,
        [LastUpdatedBy]   int NOT NULL
    );
END;

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_SurveyTheme_DepartmentId' AND object_id = OBJECT_ID(N'[dbo].[SurveyTheme]'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_SurveyTheme_DepartmentId] ON [dbo].[SurveyTheme] ([DepartmentId], [Name])
        WHERE [IsDeleted] = 0;
END;

IF OBJECT_ID(N'[dbo].[SurveyDesign]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[SurveyDesign]
    (
        [SurveyDesignId] int IDENTITY(1, 1) NOT NULL CONSTRAINT [PK_SurveyDesign] PRIMARY KEY CLUSTERED,
        [SurveyId]       int NOT NULL CONSTRAINT [FK_SurveyDesign_Survey] REFERENCES [dbo].[Survey] ([SurveyId]),
        [SurveyThemeId]  int NULL CONSTRAINT [FK_SurveyDesign_SurveyTheme] REFERENCES [dbo].[SurveyTheme] ([SurveyThemeId]),
        [OverridesJson]  nvarchar(max) NOT NULL CONSTRAINT [CK_SurveyDesign_OverridesJson] CHECK (ISJSON([OverridesJson]) = 1),
        [ThankYouJson]   nvarchar(max) NOT NULL CONSTRAINT [CK_SurveyDesign_ThankYouJson] CHECK (ISJSON([ThankYouJson]) = 1),
        [IsDeleted]      bit NOT NULL,
        [Created]        datetime2(3) NOT NULL,
        [CreatedBy]      int NOT NULL,
        [LastUpdated]    datetime2(3) NOT NULL,
        [LastUpdatedBy]  int NOT NULL
    );
END;

/* One active design per survey; the index also serves the foreign key and every read by survey. */
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_SurveyDesign_SurveyId' AND object_id = OBJECT_ID(N'[dbo].[SurveyDesign]'))
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [UX_SurveyDesign_SurveyId] ON [dbo].[SurveyDesign] ([SurveyId])
        WHERE [IsDeleted] = 0;
END;

/* Unfiltered, so the foreign key check on a theme delete never scans: deleted designs still reference their theme. */
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_SurveyDesign_SurveyThemeId' AND object_id = OBJECT_ID(N'[dbo].[SurveyDesign]'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_SurveyDesign_SurveyThemeId] ON [dbo].[SurveyDesign] ([SurveyThemeId]);
END;

/* The GSS themes every department can use, besides the built-in default. Added once, by name. */
IF NOT EXISTS (SELECT 1 FROM [dbo].[SurveyTheme] WHERE [DepartmentId] IS NULL AND LOWER([Name]) = N'ocean')
BEGIN
    INSERT INTO [dbo].[SurveyTheme]
        ([DepartmentId], [Name], [TokensJson], [LockedPathsJson], [Version],
         [IsDeleted], [Created], [CreatedBy], [LastUpdated], [LastUpdatedBy])
    VALUES
        (NULL, N'Ocean',
         N'{"background.color":"#F3F8FE","background.imageAssetId":null,"background.kind":"grid","background.patternColor":"#CFE0F7","card.radius":16,"card.style":"elevated","choices":"boxes","color.background":"theme","color.primary":"#1F5FBF","density":"comfortable","font.family":"Noto Serif","font.size.heading":28,"font.size.question":16,"font.size.text":15,"header.align":"left","header.imageAssetId":null,"header.layout":"banner","header.logoAssetId":null,"progressBar":true}',
         N'[]', 1, 0, SYSUTCDATETIME(), 0, SYSUTCDATETIME(), 0);
END;

IF NOT EXISTS (SELECT 1 FROM [dbo].[SurveyTheme] WHERE [DepartmentId] IS NULL AND LOWER([Name]) = N'garden')
BEGIN
    INSERT INTO [dbo].[SurveyTheme]
        ([DepartmentId], [Name], [TokensJson], [LockedPathsJson], [Version],
         [IsDeleted], [Created], [CreatedBy], [LastUpdated], [LastUpdatedBy])
    VALUES
        (NULL, N'Garden',
         N'{"background.color":"#F1F8F3","background.imageAssetId":null,"background.kind":"dots","background.patternColor":"#B9DCC6","card.radius":24,"card.style":"elevated","choices":"chips","color.background":"theme","color.primary":"#2E7D4F","density":"comfortable","font.family":"Mukta","font.size.heading":28,"font.size.question":16,"font.size.text":15,"header.align":"left","header.imageAssetId":null,"header.layout":"banner","header.logoAssetId":null,"progressBar":true}',
         N'[]', 1, 0, SYSUTCDATETIME(), 0, SYSUTCDATETIME(), 0);
END;
