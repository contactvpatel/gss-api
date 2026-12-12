/* GSS-025: the dbo.SurveyResponse index of the share link queries ("my response": SurveyId, the survey's link GUIDs,
   CreatedBy; and the per-link count: SurveyId, ApplicationId). dbo.SurveyResponse is a legacy table that already holds
   data in production, so where the edition allows it the index is built online and resumable, which cannot run in a
   transaction (hence the NoTransaction name). Online builds need Enterprise, Developer or Azure SQL, and resumable ones
   SQL Server 2019 or later; Standard, Express and older servers (a developer's local container) build it offline instead,
   which is fine on a small table. GSS-024 first created this index offline; it is unreleased, so it no longer does, and
   an environment that already ran it keeps the index (the guard sees it). */
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_SurveyResponse_SurveyId_ApplicationId_CreatedBy' AND object_id = OBJECT_ID(N'[dbo].[SurveyResponse]'))
BEGIN
    /* The edition check is made when a statement compiles, so the online build runs as dynamic SQL, only where it is allowed. */
    DECLARE @sql nvarchar(max) = N'CREATE NONCLUSTERED INDEX [IX_SurveyResponse_SurveyId_ApplicationId_CreatedBy]
        ON [dbo].[SurveyResponse] ([SurveyId], [ApplicationId], [CreatedBy])
        WHERE [IsDeleted] = 0';

    IF CAST(SERVERPROPERTY('EngineEdition') AS int) IN (5, 8)
        OR (CAST(SERVERPROPERTY('EngineEdition') AS int) = 3 AND CAST(SERVERPROPERTY('ProductMajorVersion') AS int) >= 15)
    BEGIN
        SET @sql += N' WITH (ONLINE = ON, RESUMABLE = ON)';
    END;

    EXEC sys.sp_executesql @sql;
END;
