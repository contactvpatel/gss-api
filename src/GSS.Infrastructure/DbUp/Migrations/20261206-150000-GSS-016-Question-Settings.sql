/* GSS-016: options of a question's type as JSON (decimal places, currency code, consent terms), e.g.
   {"decimalPlaces":2,"currencyCode":"INR"}. Nullable: existing questions, and every question inserted without the
   column (the legacy app, and old pods during a rolling deploy), have none. */
IF COL_LENGTH(N'[dbo].[Question]', N'Settings') IS NULL
BEGIN
    ALTER TABLE [dbo].[Question]
        ADD [Settings] nvarchar(max) NULL;
END;
