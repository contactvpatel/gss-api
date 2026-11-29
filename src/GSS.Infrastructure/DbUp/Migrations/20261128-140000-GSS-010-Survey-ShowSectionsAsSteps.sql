/* GSS-010: a survey shows one section at a time (1) or every section on one page (0). Existing surveys, and every
   survey inserted without the column (the legacy app, and old pods during a rolling deploy), show every section. */
IF COL_LENGTH(N'[dbo].[Survey]', N'ShowSectionsAsSteps') IS NULL
BEGIN
    ALTER TABLE [dbo].[Survey]
        ADD [ShowSectionsAsSteps] bit NOT NULL
            CONSTRAINT [DF_Survey_ShowSectionsAsSteps] DEFAULT (0);
END;
