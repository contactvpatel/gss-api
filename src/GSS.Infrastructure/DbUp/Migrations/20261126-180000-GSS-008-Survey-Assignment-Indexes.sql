/* GSS-008: assignments are read by survey, their owners and occurrences by assignment. */
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_SurveyAssignment_SurveyId' AND object_id = OBJECT_ID(N'[dbo].[SurveyAssignment]'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_SurveyAssignment_SurveyId] ON [dbo].[SurveyAssignment] ([SurveyId]);
END;

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_SurveyAssignmentOwner_SurveyAssignmentId' AND object_id = OBJECT_ID(N'[dbo].[SurveyAssignmentOwner]'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_SurveyAssignmentOwner_SurveyAssignmentId] ON [dbo].[SurveyAssignmentOwner] ([SurveyAssignmentId]);
END;

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_SurveyOccurrence_SurveyAssignmentId' AND object_id = OBJECT_ID(N'[dbo].[SurveyOccurrence]'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_SurveyOccurrence_SurveyAssignmentId] ON [dbo].[SurveyOccurrence] ([SurveyAssignmentId]);
END;
