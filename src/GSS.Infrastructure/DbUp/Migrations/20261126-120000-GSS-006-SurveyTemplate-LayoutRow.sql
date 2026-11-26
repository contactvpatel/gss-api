/* GSS-006: questions sharing a LayoutRow are shown side by side. NULL = a row of its own (all existing data). */
IF COL_LENGTH(N'[dbo].[SurveyTemplate]', N'LayoutRow') IS NULL
BEGIN
    ALTER TABLE [dbo].[SurveyTemplate] ADD [LayoutRow] int NULL;
END;
