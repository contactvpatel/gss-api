/* GSS-007: the schedule, owner and coverage tables are read and written by survey. */
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_SurveySchedule_SurveyId' AND object_id = OBJECT_ID(N'[dbo].[SurveySchedule]'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_SurveySchedule_SurveyId] ON [dbo].[SurveySchedule] ([SurveyId]);
END;

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_SurveyOwner_SurveyId' AND object_id = OBJECT_ID(N'[dbo].[SurveyOwner]'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_SurveyOwner_SurveyId] ON [dbo].[SurveyOwner] ([SurveyId]);
END;

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_SurveyEntity_SurveyId' AND object_id = OBJECT_ID(N'[dbo].[SurveyEntity]'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_SurveyEntity_SurveyId] ON [dbo].[SurveyEntity] ([SurveyId]);
END;
