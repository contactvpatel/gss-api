/* GSS-015: a survey shows each question's text beside its answer (1) or above it (0), for every question of the
   survey. Existing surveys, and every survey inserted without the column (the legacy app, and old pods during a
   rolling deploy), show the text above the answer. */
IF COL_LENGTH(N'[dbo].[Survey]', N'ShowQuestionsSideBySide') IS NULL
BEGIN
    ALTER TABLE [dbo].[Survey]
        ADD [ShowQuestionsSideBySide] bit NOT NULL
            CONSTRAINT [DF_Survey_ShowQuestionsSideBySide] DEFAULT (0);
END;
