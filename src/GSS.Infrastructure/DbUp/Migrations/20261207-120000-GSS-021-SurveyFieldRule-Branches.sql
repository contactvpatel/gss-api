/* GSS-021: logic and branching. dbo.SurveyFieldRuleBranch holds what a field rule does to sections and to the way
   through a survey: show or hide a section, go to a later section, or end the survey (optionally on its own ending
   page). A new table, so the legacy app and old pods never read it: their rules keep showing and hiding questions
   only, and a survey answered there shows every section. */
IF OBJECT_ID(N'[dbo].[SurveyFieldRuleBranch]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[SurveyFieldRuleBranch]
    (
        [SurveyFieldRuleBranchId] int IDENTITY(1, 1) NOT NULL CONSTRAINT [PK_SurveyFieldRuleBranch] PRIMARY KEY CLUSTERED,
        [SurveyFieldRuleId]       int NOT NULL
            CONSTRAINT [FK_SurveyFieldRuleBranch_SurveyFieldRule] REFERENCES [dbo].[SurveyFieldRule] ([SurveyFieldRuleId]),
        [BranchType]              varchar(20) NOT NULL
            CONSTRAINT [CK_SurveyFieldRuleBranch_BranchType]
                CHECK ([BranchType] IN ('ShowSection', 'HideSection', 'GoToSection', 'EndSurvey')),
        [SectionId]               int NULL
            CONSTRAINT [FK_SurveyFieldRuleBranch_Section] REFERENCES [dbo].[Section] ([SectionId]),
        [EndingJson]              nvarchar(max) NULL
            CONSTRAINT [CK_SurveyFieldRuleBranch_EndingJson] CHECK ([EndingJson] IS NULL OR ISJSON([EndingJson]) = 1),
        [IsDeleted]               bit NOT NULL,
        [Created]                 datetime2(3) NOT NULL,
        [CreatedBy]               int NOT NULL,
        [LastUpdated]             datetime2(3) NOT NULL,
        [LastUpdatedBy]           int NOT NULL,
        /* A section action names its section; ending the survey names none, and only it may carry an ending page. */
        CONSTRAINT [CK_SurveyFieldRuleBranch_Target] CHECK (
            ([BranchType] = 'EndSurvey' AND [SectionId] IS NULL)
            OR ([BranchType] <> 'EndSurvey' AND [SectionId] IS NOT NULL AND [EndingJson] IS NULL))
    );
END;

/* Unfiltered, so the foreign key checks never scan: deleted branches still reference their rule and section. */
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_SurveyFieldRuleBranch_SurveyFieldRuleId' AND object_id = OBJECT_ID(N'[dbo].[SurveyFieldRuleBranch]'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_SurveyFieldRuleBranch_SurveyFieldRuleId] ON [dbo].[SurveyFieldRuleBranch] ([SurveyFieldRuleId]);
END;

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_SurveyFieldRuleBranch_SectionId' AND object_id = OBJECT_ID(N'[dbo].[SurveyFieldRuleBranch]'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_SurveyFieldRuleBranch_SectionId] ON [dbo].[SurveyFieldRuleBranch] ([SectionId]);
END;
