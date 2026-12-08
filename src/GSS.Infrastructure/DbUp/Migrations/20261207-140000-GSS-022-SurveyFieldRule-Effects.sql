/* GSS-022: rule actions beyond show and hide. dbo.SurveyFieldRuleEffect holds what a field rule does to a question
   besides showing or hiding it: make it required, enable or disable it, or set its answer (one of its options, or a
   typed value). A new table rather than new ActionId codes, so the legacy app's rule form never offers them and its
   answer form, like old pods, never reads them: a survey answered there applies show and hide only. */
IF OBJECT_ID(N'[dbo].[SurveyFieldRuleEffect]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[SurveyFieldRuleEffect]
    (
        [SurveyFieldRuleEffectId] int IDENTITY(1, 1) NOT NULL CONSTRAINT [PK_SurveyFieldRuleEffect] PRIMARY KEY CLUSTERED,
        [SurveyFieldRuleId]       int NOT NULL
            CONSTRAINT [FK_SurveyFieldRuleEffect_SurveyFieldRule] REFERENCES [dbo].[SurveyFieldRule] ([SurveyFieldRuleId]),
        [EffectType]              varchar(20) NOT NULL
            CONSTRAINT [CK_SurveyFieldRuleEffect_EffectType]
                CHECK ([EffectType] IN ('Require', 'Enable', 'Disable', 'SetValue')),
        [QuestionId]              int NOT NULL
            CONSTRAINT [FK_SurveyFieldRuleEffect_Question] REFERENCES [dbo].[Question] ([QuestionId]),
        [ResponseId]              int NULL
            CONSTRAINT [FK_SurveyFieldRuleEffect_Response] REFERENCES [dbo].[Response] ([ResponseId]),
        [Value]                   nvarchar(500) NULL,
        [IsDeleted]               bit NOT NULL,
        [Created]                 datetime2(3) NOT NULL,
        [CreatedBy]               int NOT NULL,
        [LastUpdated]             datetime2(3) NOT NULL,
        [LastUpdatedBy]           int NOT NULL,
        /* Setting a value names an option or a typed value, never both; the other effects name neither. */
        CONSTRAINT [CK_SurveyFieldRuleEffect_Value] CHECK (
            ([EffectType] = 'SetValue' AND (([ResponseId] IS NOT NULL AND [Value] IS NULL) OR ([ResponseId] IS NULL AND [Value] IS NOT NULL)))
            OR ([EffectType] <> 'SetValue' AND [ResponseId] IS NULL AND [Value] IS NULL))
    );
END;

/* Unfiltered, so the foreign key checks never scan: deleted effects still reference their rule, question and option. */
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_SurveyFieldRuleEffect_SurveyFieldRuleId' AND object_id = OBJECT_ID(N'[dbo].[SurveyFieldRuleEffect]'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_SurveyFieldRuleEffect_SurveyFieldRuleId] ON [dbo].[SurveyFieldRuleEffect] ([SurveyFieldRuleId]);
END;

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_SurveyFieldRuleEffect_QuestionId' AND object_id = OBJECT_ID(N'[dbo].[SurveyFieldRuleEffect]'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_SurveyFieldRuleEffect_QuestionId] ON [dbo].[SurveyFieldRuleEffect] ([QuestionId]);
END;

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_SurveyFieldRuleEffect_ResponseId' AND object_id = OBJECT_ID(N'[dbo].[SurveyFieldRuleEffect]'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_SurveyFieldRuleEffect_ResponseId] ON [dbo].[SurveyFieldRuleEffect] ([ResponseId]);
END;
