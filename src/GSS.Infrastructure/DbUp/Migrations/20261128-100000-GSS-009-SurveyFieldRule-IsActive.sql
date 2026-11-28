/* GSS-009: a field rule can be switched off without deleting it. Existing rules are active, and so is every rule
   inserted without the column (the legacy app, and old pods during a rolling deploy). */
IF COL_LENGTH(N'[dbo].[SurveyFieldRule]', N'IsActive') IS NULL
BEGIN
    ALTER TABLE [dbo].[SurveyFieldRule]
        ADD [IsActive] bit NOT NULL
            CONSTRAINT [DF_SurveyFieldRule_IsActive] DEFAULT (1);
END;
