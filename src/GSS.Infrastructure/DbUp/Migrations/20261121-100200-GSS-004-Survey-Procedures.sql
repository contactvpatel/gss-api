/*
 * GSS survey schema, part 3: stored procedures (copy of the production schema).
 *
 * Depends on the table types, tables, view and functions of parts 1 and 2.
 * Re-runnable: every object is created only when it does not exist yet; existing objects are left untouched.
 */

IF OBJECT_ID(N'[dbo].[KaryakarReportDataDump]') IS NOT NULL SET NOEXEC ON;
GO

CREATE PROCEDURE [dbo].[KaryakarReportDataDump]
    (
      @SurveyId INT ,
      @SurveyOccurrenceIds dbo.SurveyOccurrenceUDT READONLY
    )
AS
    BEGIN

        SET NOCOUNT ON

		DECLARE @sql NVARCHAR(MAX)

        DECLARE @Questions TABLE
            (
              QuestionName VARCHAR(128) , -- Due to QUOTENAME Length Limitation of 128 Characters
              QuestionOrder INT
            )

        INSERT  INTO @Questions
		SELECT  CONVERT(VARCHAR(128), q.[Name]), -- Due to QUOTENAME Length Limitation of 128 Characters
                CONVERT(INT, st.QuestionOrder)
        FROM    dbo.SurveyTemplate st WITH (NOLOCK)
        INNER JOIN dbo.Question q WITH (NOLOCK) ON st.QuestionId = q.QuestionId
        WHERE   st.SurveyId = @SurveyId AND st.IsDeleted = 0 AND q.IsDeleted = 0
        ORDER BY st.QuestionOrder

        DECLARE @columns NVARCHAR(MAX), @selectcolumns NVARCHAR(MAX);

		SET @columns = N''
        SELECT  @columns += N', p.' + QUOTENAME(QuestionName)
        FROM    ( SELECT    QuestionName
                  FROM      @Questions
                ) AS x

        SET @selectcolumns = N'' ;
        SELECT  @selectcolumns += N', COALESCE(p.' + QUOTENAME(QuestionName)
                + ', '''') ' + QUOTENAME(QuestionName)
        FROM    ( SELECT    QuestionName
                  FROM      @Questions
                ) AS x

		SET @sql = N'

		SELECT  p.GeoLevelId,
				p.EntityId,
				p.PersonId,
				p.SurveyEndDate,
				p.SurveyDueDate,
				FORMAT (p.LastUpdated, ''yyyy-MM-dd'') ''SurveySubmissionDate'', '

		SET @sql = @sql + N'
				' + STUFF(@selectcolumns, 1, 2, '')
			+ '
		FROM
		(
			SELECT	sa.GeoLevelId,
					sa.EntityId,
					sa.PersonId,
					soo.SurveyEndDate,
					soo.SurveyDueDate,
					sr.LastUpdated, '

		SET @sql = @sql + N'
				q.[Name] AS ''QuestionName'',
				[dbo].[GetResponseValue](q.QuestionId, q.QuestionTypeId, sra.ResponseId, r.[Name], sra.[Value]) ''ResponseValue''
		FROM    dbo.Survey s WITH (NOLOCK)
				INNER JOIN dbo.SurveyTemplate st WITH (NOLOCK) ON s.SurveyId = st.SurveyId AND st.IsDeleted = 0
				LEFT OUTER JOIN dbo.SurveyResponse sr WITH (NOLOCK) ON s.SurveyId = sr.SurveyId AND s.SurveyId = ' + CONVERT(VARCHAR(10), @SurveyId) + '  AND sr.IsDeleted = 0
				LEFT OUTER JOIN dbo.SurveyResponseAnswer sra WITH (NOLOCK) ON sr.SurveyResponseId = sra.SurveyResponseId  AND sra.IsDeleted = 0
				LEFT OUTER JOIN dbo.Question q WITH (NOLOCK) ON sra.QuestionId = q.QuestionId AND q.IsDeleted = 0
				LEFT OUTER JOIN dbo.Response r WITH (NOLOCK) ON sra.ResponseId = r.ResponseId AND r.IsDeleted = 0
				RIGHT JOIN @SurveyOccurrenceIds so ON sr.SurveyOccurrenceId = so.SurveyOccurrenceId
				INNER JOIN SurveyOccurrence soo WITH (NOLOCK) ON so.SurveyOccurrenceId = soo.SurveyOccurrenceId
				INNER JOIN SurveyAssignment sa WITH (NOLOCK) ON soo.SurveyAssignmentId = sa.SurveyAssignmentId
		) AS j
		PIVOT
		(
			MAX([ResponseValue]) FOR QuestionName IN ('
			+ STUFF(REPLACE(@columns, ', p.[', ',['), 1, 1, '')
			+ ')
		) AS p
		ORDER BY p.GeoLevelId, p.EntityId, p.PersonId, p.SurveyEndDate'

		EXEC sp_executesql @sql, N'@SurveyOccurrenceIds dbo.SurveyOccurrenceUDT READONLY', @SurveyOccurrenceIds

    END
GO

SET NOEXEC OFF;
GO

IF OBJECT_ID(N'[dbo].[SurveyData]') IS NOT NULL SET NOEXEC ON;
GO

CREATE PROCEDURE [dbo].[SurveyData]
    (
      @SurveyId INT ,
      @EventIds NVARCHAR(MAX)
    )
AS
    BEGIN

        SET NOCOUNT ON

		DECLARE @sql NVARCHAR(MAX)

        DECLARE @DepartmentId INT
		DECLARE @SurveyAssignmentTypeId INT
		DECLARE @SurveyYear INT

		SELECT	@DepartmentId = s.DepartmentId,
				@SurveyAssignmentTypeId = s.SurveyAssignmentTypeId
        FROM Survey s WITH (NOLOCK)
		WHERE s.SurveyId = @SurveyId
		AND s.IsDeleted = 0

        DECLARE @Questions TABLE
            (
              QuestionName NVARCHAR(128) , -- Due to QUOTENAME Length Limitation of 128 Characters
              QuestionOrder INT
            )


		INSERT  INTO @Questions
		SELECT  IIF(q.[Name]='Other',CONVERT(VARCHAR(128), (q.[Name] + '_' + CAST(q.QuestionId as varchar(20)))), CONVERT(VARCHAR(128) , q.[Name])) 'QuestionName', -- Due to QUOTENAME Length Limitation of 128 Characters
				CONVERT(INT, st.QuestionOrder) 'QuestionOrder'
		FROM    dbo.SurveyTemplate st WITH (NOLOCK)
		INNER JOIN dbo.Question q WITH (NOLOCK) ON st.QuestionId = q.QuestionId
		WHERE  st.SurveyId = @SurveyId AND st.IsDeleted = 0 AND q.IsDeleted = 0
		ORDER BY st.QuestionOrder ASC

        DECLARE @columns NVARCHAR(MAX), @selectcolumns NVARCHAR(MAX);

		SET @columns = N''
        SELECT @columns += N', p.' + QUOTENAME(QuestionName)
               FROM @Questions order by QuestionOrder


        SET @selectcolumns = N'' ;
          SELECT @selectcolumns += N', COALESCE(p.' + QUOTENAME(QuestionName)
                + ', '''') ' + QUOTENAME(QuestionName)
                  FROM @Questions order by QuestionOrder

		DECLARE @EventIdTable dbo.EventUDT

		IF @EventIds IS NOT NULL OR @EventIds <> ''
		BEGIN

			INSERT INTO @EventIdTable
			SELECT DISTINCT CONVERT(INT, value) FROM STRING_SPLIT(@EventIds, ',')

			SET @sql = N'

			SELECT  p.SurveyResponseId,
					p.EventId,
					p.PersonEntityId,
					p.PersonId, '

			SET @sql = @sql + N'
					' + STUFF(@selectcolumns, 1, 2, '')
				+ '
			FROM
			(
				SELECT	sr.SurveyResponseId,
						sr.EventId,
						sr.PersonEntityId,
						sr.PersonId, '

			SET @sql = @sql + N'
					q.[Name] AS ''QuestionName'',
					[dbo].[GetResponseValue](q.QuestionId, q.QuestionTypeId, sra.ResponseId, r.[Name], sra.[Value]) ''ResponseValue''
			FROM    dbo.Survey s WITH (NOLOCK)
					INNER JOIN dbo.SurveyTemplate st WITH (NOLOCK) ON s.SurveyId = st.SurveyId AND st.IsDeleted = 0
					LEFT OUTER JOIN dbo.SurveyResponse sr WITH (NOLOCK) ON s.SurveyId = sr.SurveyId AND s.SurveyId = ' + CONVERT(VARCHAR(10), @SurveyId) + '  AND sr.IsDeleted = 0
					LEFT OUTER JOIN dbo.SurveyResponseAnswer sra WITH (NOLOCK) ON sr.SurveyResponseId = sra.SurveyResponseId  AND sra.IsDeleted = 0
					LEFT OUTER JOIN dbo.Question q WITH (NOLOCK) ON sra.QuestionId = q.QuestionId AND q.IsDeleted = 0
					LEFT OUTER JOIN dbo.Response r WITH (NOLOCK) ON sra.ResponseId = r.ResponseId AND r.IsDeleted = 0
					RIGHT JOIN @EventIdTable ee ON sr.EventId = ee.EventId
			) AS j
			PIVOT
			(
				MAX([ResponseValue]) FOR QuestionName IN ('
				+ STUFF(REPLACE(@columns, ', p.[', ',['), 1, 1, '')
				+ ')
			) AS p
			ORDER BY p.EventId'

			EXEC sp_executesql @sql, N'@EventIdTable dbo.EventUDT READONLY', @EventIdTable

		END
		ELSE
		BEGIN

			SET @sql = N'

			SELECT  p.SurveyResponseId,
					p.EventId,
					p.PersonEntityId,
					p.PersonId, '

			SET @sql = @sql + N'
					' + STUFF(@selectcolumns, 1, 2, '')
				+ '
			FROM
			(
				SELECT	ee.SurveyResponseId,
						ee.EventId,
						ee.PersonEntityId,
						ee.PersonId, '

			SET @sql = @sql + N'
					q.[Name] AS ''QuestionName'',
					[dbo].[GetResponseValue](q.QuestionId, q.QuestionTypeId, sra.ResponseId, r.[Name], sra.[Value]) ''ResponseValue''
			FROM    dbo.Survey s WITH (NOLOCK)
					INNER JOIN dbo.SurveyTemplate st WITH (NOLOCK) ON s.SurveyId = st.SurveyId AND st.IsDeleted = 0
					LEFT OUTER JOIN dbo.SurveyResponse sr WITH (NOLOCK) ON s.SurveyId = sr.SurveyId AND s.SurveyId = ' + CONVERT(VARCHAR(10), @SurveyId) + '  AND sr.IsDeleted = 0
					LEFT OUTER JOIN dbo.SurveyResponseAnswer sra WITH (NOLOCK) ON sr.SurveyResponseId = sra.SurveyResponseId  AND sra.IsDeleted = 0
					LEFT OUTER JOIN dbo.Question q WITH (NOLOCK) ON sra.QuestionId = q.QuestionId AND q.IsDeleted = 0
					LEFT OUTER JOIN dbo.Response r WITH (NOLOCK) ON sra.ResponseId = r.ResponseId AND r.IsDeleted = 0
			) AS j
			PIVOT
			(
				MAX([ResponseValue]) FOR QuestionName IN ('
				+ STUFF(REPLACE(@columns, ', p.[', ',['), 1, 1, '')
				+ ')
			) AS p
			ORDER BY p.EventId'

			EXEC sp_executesql @sql, N'@EventIdTable dbo.EventUDT READONLY', @EventIdTable

		END

    END
GO

SET NOEXEC OFF;
GO

IF OBJECT_ID(N'[dbo].[SurveyDataAnalysis]') IS NOT NULL SET NOEXEC ON;
GO

--exec SurveyDataAnalysis 127
CREATE PROCEDURE [dbo].[SurveyDataAnalysis]
(
    @SurveyId INT
)
AS
BEGIN
    SET NOCOUNT ON

SELECT st.QuestionOrder,
       qr.DisplayOrder,
       q.Name                                                                                                                                                    AS Question,
       r.Name                                                                                                                                                    AS Response,
       Cast(Round(Cast(( (SELECT Count(*)
                          FROM   SurveyResponseAnswer sra
                                 INNER JOIN SurveyResponse sr
                                   ON sra.SurveyResponseId = sr.SurveyResponseId
                                      AND sr.SurveyId = s.SurveyId
                                      AND sra.QuestionId = q.QuestionId
                                      AND sra.ResponseId = r.ResponseId) * 100.0 / (SELECT Count(*)
                                                                                    FROM   SurveyResponse sr
                                                                                    WHERE  sr.SurveyId = s.SurveyId) )AS NVARCHAR(100)), 0)AS NVARCHAR(50)) + '%'AS ResponsePercentage
FROM   Survey s
       INNER JOIN SurveyTemplate st
         ON s.SurveyId = st.SurveyId
       INNER JOIN Question q
         ON st.QuestionId = q.QuestionId
            AND q.QuestionTypeId IN (SELECT CodeId
                                     FROM   Code
                                     WHERE  CodeGroupId = 12
                                            AND Name IN( 'Drop Down', 'KathaSevak Drop Down', 'Pujya Saint Name Drop Down', 'Multiple Radio Button',
                                                         'Rating Options', 'Rating Slider' ))
       INNER JOIN QuestionResponse qr
         ON q.QuestionId = qr.QuestionId
            AND qr.IsDeleted = 0
       INNER JOIN Response r
         ON r.ResponseId = qr.ResponseId
WHERE  s.SurveyId = @SurveyId
UNION ALL
SELECT st.QuestionOrder,
       qr.DisplayOrder,
       q.Name                                                                                                                                              AS Question,
       r.Name                                                                                                                                              AS Response,
       Cast(Round(Cast(( (SELECT Count(*)
                          FROM   SurveyResponseAnswer sra
                                 OUTER APPLY String_split (sra.Value, ',') CS
                                 INNER JOIN SurveyResponse sr
                                   ON sra.SurveyResponseId = sr.SurveyResponseId
                                      AND sr.SurveyId = s.SurveyId
                                      AND sra.QuestionId = q.QuestionId
                                      AND sra.ResponseId IS NULL
                                      AND sra.Value IS NOT NULL
                                      AND cs.value = r.ResponseId) * 100.0 / (SELECT Count(*)
                                                                              FROM   SurveyResponse sr
                                                                              WHERE  sr.SurveyId = s.SurveyId) )AS NVARCHAR(100)), 0)AS NVARCHAR(50)) + '%'AS ResponsePercentage
FROM   Survey s
       INNER JOIN SurveyTemplate st
         ON s.SurveyId = st.SurveyId
       INNER JOIN Question q
         ON st.QuestionId = q.QuestionId
            AND q.QuestionTypeId IN (SELECT CodeId
                                     FROM   Code
                                     WHERE  CodeGroupId = 12
                                            AND Name IN( 'Multiple CheckBox', 'Reorder Response Options' ))
       INNER JOIN QuestionResponse qr
         ON q.QuestionId = qr.QuestionId
            AND qr.IsDeleted = 0
       INNER JOIN Response r
         ON r.ResponseId = qr.ResponseId
WHERE  s.SurveyId = @SurveyId
ORDER  BY QuestionOrder,
          DisplayOrder

END
GO

SET NOEXEC OFF;
GO

IF OBJECT_ID(N'[dbo].[SurveyDataDump]') IS NOT NULL SET NOEXEC ON;
GO

-- =============================================
-- Optimized Survey Data Dump Stored Procedure
-- Performance improvements over SurveyDataDump:
-- 1. Optimized dynamic SQL generation
-- 2. Inlined GetResponseValue function logic
-- 3. Improved join patterns and query structure
-- 4. Better parameter handling and validation
-- 5. Enhanced error handling and logging
-- =============================================

CREATE PROCEDURE [dbo].[SurveyDataDump]
    @SurveyId INT,
    @EventEntities dbo.EventEntityUDT READONLY
AS
BEGIN
    SET NOCOUNT ON;

    -- Validate input parameters
    IF @SurveyId IS NULL OR @SurveyId <= 0
    BEGIN
        RAISERROR('Invalid SurveyId provided', 16, 1);
        RETURN;
    END

    IF NOT EXISTS (SELECT 1 FROM @EventEntities)
    BEGIN
        RAISERROR('EventEntities parameter cannot be empty', 16, 1);
        RETURN;
    END

    -- Get survey metadata with validation
    DECLARE @DepartmentId INT, @SurveyAssignmentTypeId INT;

    SELECT @DepartmentId = s.DepartmentId,
           @SurveyAssignmentTypeId = s.SurveyAssignmentTypeId
    FROM Survey s WITH (NOLOCK)
    WHERE s.SurveyId = @SurveyId
      AND s.IsDeleted = 0;

    IF @DepartmentId IS NULL
    BEGIN
        RAISERROR('Survey not found or is deleted', 16, 1);
        RETURN;
    END

    -- Build optimized dynamic SQL
    DECLARE @sql NVARCHAR(MAX);
    DECLARE @columns NVARCHAR(MAX) = '';
    DECLARE @selectcolumns NVARCHAR(MAX) = '';

    -- Get question columns with proper ordering
    SELECT @columns += N', p.' + QUOTENAME(
        LEFT(
            CASE
                WHEN q.Name = 'Other'
                THEN q.Name + CAST(q.QuestionId AS VARCHAR(20))
                ELSE q.Name
            END,
            128
        )
    )
    FROM dbo.SurveyTemplate st WITH (NOLOCK)
    INNER JOIN dbo.Question q WITH (NOLOCK) ON st.QuestionId = q.QuestionId
    WHERE st.SurveyId = @SurveyId
        AND st.IsDeleted = 0
        AND q.IsDeleted = 0
    ORDER BY st.QuestionOrder;

    -- Build select columns with inline response value logic
    SELECT @selectcolumns =
        ISNULL(@selectcolumns, N'')
        + ISNULL(
            N', COALESCE(p.'
            + QUOTENAME(
                LEFT(
                    CASE
                        WHEN q.Name = 'Other'
                        THEN q.Name + CAST(q.QuestionId AS VARCHAR(20))
                        ELSE q.Name
                    END,
                    128
                )
            )
            + N', '''') AS '
            + QUOTENAME(
                LEFT(
                    CASE
                        WHEN q.Name = 'Other'
                        THEN q.Name + CAST(q.QuestionId AS VARCHAR(20))
                        ELSE q.Name
                    END,
                    128
                )
            ),
            N''
        )
    FROM dbo.SurveyTemplate st WITH (NOLOCK)
    INNER JOIN dbo.Question q WITH (NOLOCK) ON st.QuestionId = q.QuestionId
    WHERE st.SurveyId = @SurveyId
        AND st.IsDeleted = 0
        AND q.IsDeleted = 0
    ORDER BY st.QuestionOrder;

    -- SELECT @selectcolumns += N', COALESCE(p.' + QUOTENAME(
    --     CASE WHEN q.Name = 'Other' THEN q.Name + CAST(q.QuestionId AS VARCHAR(20)) ELSE q.Name END
    -- ) + ', '''') AS ' + QUOTENAME(
    --     CASE WHEN q.Name = 'Other' THEN q.Name + CAST(q.QuestionId AS VARCHAR(20)) ELSE q.Name END
    -- )
    -- FROM dbo.SurveyTemplate st WITH (NOLOCK)
    -- INNER JOIN dbo.Question q WITH (NOLOCK) ON st.QuestionId = q.QuestionId
    -- WHERE st.SurveyId = @SurveyId
    --   AND st.IsDeleted = 0
    --   AND q.IsDeleted = 0
    -- ORDER BY st.QuestionOrder;

    -- Build the main optimized query
    SET @sql = N'
    SELECT p.EventId,
           p.EntityId' + @selectcolumns + '
    FROM (
        SELECT ee.EventId,
               ee.EntityId,
               CASE WHEN q.Name = ''Other'' THEN q.Name + CAST(q.QuestionId AS VARCHAR(20)) ELSE q.Name END AS QuestionName,
               -- Inline GetResponseValue logic for maximum performance (exact match with GetResponseValue function)
               CASE
                   -- Multiple CheckBox handling
                   WHEN qt.Name = ''Multiple CheckBox'' AND COALESCE(sra.Value, '''') <> '''' THEN
                       (SELECT STRING_AGG(r2.Name, '', '')
                        FROM dbo.Response r2 WITH (NOLOCK)
                        INNER JOIN STRING_SPLIT(sra.Value, '','') ss ON r2.ResponseId = ss.value
                        WHERE r2.IsDeleted = 0)

                   -- Center/Zone Drop Down handling
                   WHEN qt.Name IN (''Center Drop Down'', ''Zone Drop Down'') AND COALESCE(sra.ResponseId, '''') <> '''' THEN
                       (SELECT me.EntityName
                        FROM dbo.MisEntity me WITH (NOLOCK)
                        WHERE me.EntityId = sra.ResponseId)

                   -- Response ID handling (when Response name is empty)
                   WHEN COALESCE(r.Name, '''') = '''' AND COALESCE(sra.ResponseId, '''') <> '''' THEN CAST(sra.ResponseId AS NVARCHAR(50))

                   -- Response name handling
                   WHEN COALESCE(r.Name, '''') <> '''' THEN r.Name

                   -- Value handling
                   ELSE COALESCE(sra.Value, '''')
               END AS ResponseValue
        FROM @EventEntities ee
        LEFT JOIN dbo.SurveyResponse sr WITH (NOLOCK) ON ee.EventId = sr.EventId AND ee.EntityId = sr.EntityId
            AND sr.SurveyId = ' + CAST(@SurveyId AS VARCHAR(10)) + ' AND sr.IsDeleted = 0
        LEFT JOIN dbo.SurveyResponseAnswer sra WITH (NOLOCK) ON sr.SurveyResponseId = sra.SurveyResponseId
            AND sra.IsDeleted = 0
        LEFT JOIN dbo.Question q WITH (NOLOCK) ON sra.QuestionId = q.QuestionId AND q.IsDeleted = 0
        LEFT JOIN dbo.Code qt WITH (NOLOCK) ON q.QuestionTypeId = qt.CodeId
        LEFT JOIN dbo.Response r WITH (NOLOCK) ON sra.ResponseId = r.ResponseId AND r.IsDeleted = 0
        WHERE EXISTS (
            SELECT 1 FROM dbo.SurveyTemplate st WITH (NOLOCK)
            WHERE st.SurveyId = ' + CAST(@SurveyId AS VARCHAR(10)) + '
              AND st.QuestionId = q.QuestionId
              AND st.IsDeleted = 0
        )
    ) AS j
    PIVOT (
        MAX(ResponseValue) FOR QuestionName IN (' +
        STUFF(REPLACE(@columns, ', p.[', ',['), 1, 1, '') + ')
    ) AS p
    ORDER BY p.EventId, p.EntityId';

    -- Execute the optimized query
    EXEC sp_executesql @sql, N'@EventEntities dbo.EventEntityUDT READONLY', @EventEntities;

    -- Optional: Log execution for monitoring (uncomment if needed)
    -- INSERT INTO dbo.ExecutionLog (ProcedureName, ExecutionTime, Parameters)
    -- VALUES ('SurveyDataDump_Optimized', GETDATE(), 'SurveyId: ' + CAST(@SurveyId AS VARCHAR(10)));

END
GO

SET NOEXEC OFF;
GO

IF OBJECT_ID(N'[dbo].[SurveyDataDumpBySurvey]') IS NOT NULL SET NOEXEC ON;
GO

CREATE   PROCEDURE [dbo].[SurveyDataDumpBySurvey]
    @SurveyId INT
AS
BEGIN
    SET NOCOUNT ON;

    -- -------------------------------------------------------
    -- Validate inputs
    -- -------------------------------------------------------
    IF @SurveyId IS NULL OR @SurveyId <= 0
    BEGIN
        THROW 50001, 'Invalid SurveyId provided', 1;
    END

    IF NOT EXISTS (
        SELECT 1 FROM dbo.Survey WITH (NOLOCK)
        WHERE SurveyId = @SurveyId AND IsDeleted = 0
    )
    BEGIN
        THROW 50002, 'Survey not found or is deleted', 1;
    END

    -- -------------------------------------------------------
    -- Resolve pivot column names ONCE into a temp table.
    --
    -- The inner query joins to this table instead of recomputing
    -- the name expression, so the PIVOT IN-list and the produced
    -- QuestionName values can never drift apart.
    --
    -- Name rules:
    --   1. base name = Question.Name, truncated to 120 chars
    --      (leaves room for the "_<QuestionId>" suffix)
    --   2. collides with a metadata column, or duplicated across
    --      questions after truncation -> suffix "_<QuestionId>"
    -- -------------------------------------------------------
    DROP TABLE IF EXISTS #Cols;

    CREATE TABLE #Cols
    (
        QuestionId    INT           NOT NULL PRIMARY KEY,
        QuestionOrder INT           NOT NULL,
        ColName       NVARCHAR(128) NOT NULL
    );

    ;WITH TemplateQuestions AS
    (
        SELECT st.QuestionId,
               -- lowest QuestionOrder wins if a question is templated twice
               MIN(st.QuestionOrder) AS QuestionOrder,
               LEFT(LTRIM(RTRIM(q.Name)), 120) AS BaseName
        FROM dbo.SurveyTemplate st WITH (NOLOCK)
        INNER JOIN dbo.Question q WITH (NOLOCK)
                ON q.QuestionId = st.QuestionId
               AND q.IsDeleted  = 0
        WHERE st.SurveyId  = @SurveyId
          AND st.IsDeleted = 0
          AND NULLIF(LTRIM(RTRIM(q.Name)), '') IS NOT NULL
        GROUP BY st.QuestionId, LEFT(LTRIM(RTRIM(q.Name)), 120)
    ),
    Flagged AS
    (
        SELECT tq.QuestionId,
               tq.QuestionOrder,
               tq.BaseName,
               COUNT(*) OVER (PARTITION BY tq.BaseName) AS NameCount
        FROM TemplateQuestions tq
    )
    INSERT INTO #Cols (QuestionId, QuestionOrder, ColName)
    SELECT f.QuestionId,
           f.QuestionOrder,
           CASE
               WHEN f.NameCount > 1
                 OR f.BaseName IN ('SurveyId', 'SurveyResponseId', 'EventId', 'EntityId',
                                   'PersonId', 'PersonEntityId', 'SurveyOccurrenceId',
                                   'Created', 'LastUpdated', 'QuestionName', 'ResponseValue')
               THEN f.BaseName + '_' + CAST(f.QuestionId AS NVARCHAR(20))
               ELSE f.BaseName
           END
    FROM Flagged f;

    -- -------------------------------------------------------
    -- Build the pivot column lists.
    -- STRING_AGG ... WITHIN GROUP guarantees QuestionOrder;
    -- "SELECT @var += ..." does not.
    -- -------------------------------------------------------
    DECLARE @pivotcolumns  NVARCHAR(MAX);
    DECLARE @selectcolumns NVARCHAR(MAX);

    SELECT @pivotcolumns = STRING_AGG(CAST(QUOTENAME(c.ColName) AS NVARCHAR(MAX)), N', ')
                               WITHIN GROUP (ORDER BY c.QuestionOrder, c.QuestionId),
           @selectcolumns = STRING_AGG(
                               CAST(N', COALESCE(p.' + QUOTENAME(c.ColName)
                                    + N', '''') AS ' + QUOTENAME(c.ColName) AS NVARCHAR(MAX)), N'')
                               WITHIN GROUP (ORDER BY c.QuestionOrder, c.QuestionId)
    FROM #Cols c;

    -- -------------------------------------------------------
    -- Respondent set: newest response per
    -- (EventId, EntityId, PersonId).
    --
    -- @SurveyId is passed as a real parameter, not concatenated,
    -- so the dynamic plan is reusable across surveys.
    -- -------------------------------------------------------
    DECLARE @sql NVARCHAR(MAX);
    DECLARE @params NVARCHAR(100) = N'@SurveyId INT';

    DECLARE @responseCte NVARCHAR(MAX) = N'
    WITH Responses AS (
        SELECT sr.SurveyResponseId,
               sr.SurveyId,
               sr.EventId,
               sr.EntityId,
               sr.PersonId,
               sr.PersonEntityId,
               sr.SurveyOccurrenceId,
               sr.Created,
               ROW_NUMBER() OVER (
                   PARTITION BY sr.EventId, sr.EntityId, sr.PersonId
                   ORDER BY sr.SurveyResponseId DESC
               ) AS rn
        FROM dbo.SurveyResponse sr WITH (NOLOCK)
        WHERE sr.SurveyId  = @SurveyId
          AND sr.IsDeleted = 0
    ),
    FilteredResponses AS (
        SELECT * FROM Responses WHERE rn = 1
    )';

    -- -------------------------------------------------------
    -- No questions on the template: return metadata only.
    -- The original proc produced malformed dynamic SQL here.
    -- -------------------------------------------------------
    IF @pivotcolumns IS NULL
    BEGIN
        SET @sql = @responseCte + N'
        SELECT r.SurveyId, r.SurveyResponseId, r.EventId, r.EntityId,
               r.PersonId, r.PersonEntityId, r.SurveyOccurrenceId, r.Created
        FROM FilteredResponses r
        ORDER BY r.EventId, r.EntityId, r.SurveyResponseId;';

        EXEC sp_executesql @sql, @params, @SurveyId;
        RETURN;
    END

    -- -------------------------------------------------------
    -- Main pivot query.
    --
    -- Part 1 emits one row per answered question.
    -- Part 2 emits a NULL-question row per response so that
    -- responses with zero stored answers still appear (the
    -- original proc silently dropped them: its WHERE EXISTS on
    -- SurveyTemplate cancelled out every LEFT JOIN above it).
    -- -------------------------------------------------------
    SET @sql = @responseCte + N'
    SELECT p.SurveyId, p.SurveyResponseId, p.EventId, p.EntityId,
           p.PersonId, p.PersonEntityId, p.SurveyOccurrenceId, p.Created'
    + @selectcolumns + N'
    FROM (
        SELECT r.SurveyId, r.SurveyResponseId, r.EventId, r.EntityId,
               r.PersonId, r.PersonEntityId, r.SurveyOccurrenceId, r.Created,
               c.ColName AS QuestionName,
               CASE
                   -- Multiple CheckBox: Value holds a CSV of ResponseIds.
                   -- TRY_CAST so a non-numeric entry yields no match
                   -- instead of aborting the whole dump.
                   WHEN qt.Name IN (''Multiple CheckBox'', ''Multiple CheckBox With Other'')
                    AND NULLIF(sra.Value, '''') IS NOT NULL THEN
                       (SELECT STRING_AGG(r2.Name, '', '') WITHIN GROUP (ORDER BY r2.Name)
                        FROM   dbo.Response r2 WITH (NOLOCK)
                        INNER JOIN STRING_SPLIT(sra.Value, '','') ss
                               ON r2.ResponseId = TRY_CAST(ss.value AS INT)
                        WHERE  r2.IsDeleted = 0)

                   -- Center / Zone drop downs store a MisEntity id in ResponseId.
                   WHEN qt.Name IN (''Center Drop Down'', ''Zone Drop Down'')
                    AND sra.ResponseId IS NOT NULL THEN
                       (SELECT me.EntityName
                        FROM   dbo.MisEntity me WITH (NOLOCK)
                        WHERE  me.EntityId = sra.ResponseId)

                   -- Response row missing / unnamed: fall back to the raw id.
                   WHEN NULLIF(r1.Name, '''') IS NULL AND sra.ResponseId IS NOT NULL THEN
                       CAST(sra.ResponseId AS NVARCHAR(50))

                   WHEN NULLIF(r1.Name, '''') IS NOT NULL THEN r1.Name

                   ELSE COALESCE(sra.Value, '''')
               END AS ResponseValue
        FROM FilteredResponses r
        INNER JOIN dbo.SurveyResponseAnswer sra WITH (NOLOCK)
                ON sra.SurveyResponseId = r.SurveyResponseId
               AND sra.IsDeleted = 0
        INNER JOIN #Cols c
                ON c.QuestionId = sra.QuestionId
        INNER JOIN dbo.Question q WITH (NOLOCK)
                ON q.QuestionId = c.QuestionId
        LEFT JOIN dbo.Code     qt WITH (NOLOCK) ON qt.CodeId     = q.QuestionTypeId
        LEFT JOIN dbo.Response r1 WITH (NOLOCK) ON r1.ResponseId = sra.ResponseId
                                               AND r1.IsDeleted  = 0

        UNION ALL

        SELECT r.SurveyId, r.SurveyResponseId, r.EventId, r.EntityId,
               r.PersonId, r.PersonEntityId, r.SurveyOccurrenceId, r.Created,
               NULL AS QuestionName,
               NULL AS ResponseValue
        FROM FilteredResponses r
    ) AS j
    PIVOT (
        MAX(ResponseValue) FOR QuestionName IN (' + @pivotcolumns + N')
    ) AS p
    ORDER BY p.EventId, p.EntityId, p.SurveyResponseId;';

    EXEC sp_executesql @sql, @params, @SurveyId;

    DROP TABLE IF EXISTS #Cols;
END
GO

SET NOEXEC OFF;
GO

IF OBJECT_ID(N'[dbo].[SurveyDataExport]') IS NOT NULL SET NOEXEC ON;
GO

CREATE   PROCEDURE [dbo].[SurveyDataExport]
    @SurveyId INT,
    @EventId  INT,
    @Entities  dbo.EntityUDT READONLY
AS
BEGIN
    SET NOCOUNT ON;

    -- -------------------------------------------------------
    -- Validate inputs
    -- -------------------------------------------------------
    IF @SurveyId IS NULL OR @SurveyId <= 0
    BEGIN
        RAISERROR('Invalid SurveyId provided', 16, 1);
        RETURN;
    END

    IF @EventId IS NULL OR @EventId <= 0
    BEGIN
        RAISERROR('Invalid EventId provided', 16, 1);
        RETURN;
    END

    -- @Entities is optional: if empty, all responses for the EventId are returned.

    -- -------------------------------------------------------
    -- Validate survey exists
    -- -------------------------------------------------------
    IF NOT EXISTS (
        SELECT 1 FROM dbo.Survey WITH (NOLOCK)
        WHERE SurveyId = @SurveyId AND IsDeleted = 0
    )
    BEGIN
        RAISERROR('Survey not found or is deleted', 16, 1);
        RETURN;
    END

    -- -------------------------------------------------------
    -- Build pivot column lists from SurveyTemplate
    -- -------------------------------------------------------
    DECLARE @columns       NVARCHAR(MAX) = '';
    DECLARE @selectcolumns NVARCHAR(MAX) = '';

    SELECT @columns += N', p.' + QUOTENAME(
        LEFT(
            CASE WHEN q.Name = 'Other'
                 THEN q.Name + CAST(q.QuestionId AS VARCHAR(20))
                 ELSE q.Name
            END, 128
        )
    )
    FROM dbo.SurveyTemplate st WITH (NOLOCK)
    INNER JOIN dbo.Question  q  WITH (NOLOCK) ON st.QuestionId = q.QuestionId
    WHERE st.SurveyId  = @SurveyId
      AND st.IsDeleted = 0
      AND q.IsDeleted  = 0
    ORDER BY st.QuestionOrder;

    SELECT @selectcolumns =
        ISNULL(@selectcolumns, N'')
        + ISNULL(
            N', COALESCE(p.'
            + QUOTENAME(LEFT(CASE WHEN q.Name = 'Other' THEN q.Name + CAST(q.QuestionId AS VARCHAR(20)) ELSE q.Name END, 128))
            + N', '''') AS '
            + QUOTENAME(LEFT(CASE WHEN q.Name = 'Other' THEN q.Name + CAST(q.QuestionId AS VARCHAR(20)) ELSE q.Name END, 128)),
            N''
        )
    FROM dbo.SurveyTemplate st WITH (NOLOCK)
    INNER JOIN dbo.Question  q  WITH (NOLOCK) ON st.QuestionId = q.QuestionId
    WHERE st.SurveyId  = @SurveyId
      AND st.IsDeleted = 0
      AND q.IsDeleted  = 0
    ORDER BY st.QuestionOrder;

    -- -------------------------------------------------------
    -- Build and execute dynamic pivot query.
    -- Dynamic SQL is required only for the pivot column list.
    -- PersonEntityId is always the join/partition column.
    -- -------------------------------------------------------
    DECLARE @sql NVARCHAR(MAX);

    SET @sql = N'
    -- CTE: most recently submitted SurveyResponse per PersonId for the given EventId.
    WITH LatestResponse AS (
        SELECT SurveyResponseId,
               PersonEntityId,
               SurveyId, EventId, PersonId,
               ROW_NUMBER() OVER (
                   PARTITION BY PersonId
                   ORDER BY SurveyResponseId DESC
               ) AS rn
        FROM dbo.SurveyResponse WITH (NOLOCK)
        WHERE SurveyId  = ' + CAST(@SurveyId AS VARCHAR(10)) + N'
          AND EventId   = @EventId
          AND IsDeleted = 0
    )
    SELECT p.SurveyId, p.EventId, p.PersonId, p.PersonEntityId' + @selectcolumns + N'
    FROM (
        -- Part 1: answer rows for the most recent submission per PersonEntityId.
        -- If @Entities is empty, returns all respondents for the EventId.
        SELECT lr.SurveyId, lr.EventId, lr.PersonId, lr.PersonEntityId,
               CASE WHEN q.Name = ''Other''
                    THEN q.Name + CAST(q.QuestionId AS VARCHAR(20))
                    ELSE q.Name
               END AS QuestionName,
               CASE
                   WHEN qt.Name = ''Multiple CheckBox'' AND COALESCE(sra.Value, '''') <> '''' THEN
                       (SELECT STRING_AGG(r2.Name, '', '')
                        FROM   dbo.Response r2 WITH (NOLOCK)
                        INNER JOIN STRING_SPLIT(sra.Value, '','') ss
                               ON r2.ResponseId = ss.value
                        WHERE  r2.IsDeleted = 0)
                   WHEN qt.Name IN (''Center Drop Down'', ''Zone Drop Down'')
                    AND COALESCE(sra.ResponseId, '''') <> '''' THEN
                       (SELECT me.EntityName
                        FROM   dbo.MisEntity me WITH (NOLOCK)
                        WHERE  me.EntityId = sra.ResponseId)
                   WHEN COALESCE(r.Name, '''') = '''' AND COALESCE(sra.ResponseId, '''') <> '''' THEN
                       CAST(sra.ResponseId AS NVARCHAR(50))
                   WHEN COALESCE(r.Name, '''') <> '''' THEN r.Name
                   ELSE COALESCE(sra.Value, '''')
               END AS ResponseValue
        FROM LatestResponse lr
        INNER JOIN dbo.SurveyResponseAnswer sra WITH (NOLOCK)
               ON sra.SurveyResponseId = lr.SurveyResponseId
              AND sra.IsDeleted = 0
        INNER JOIN dbo.SurveyTemplate stq WITH (NOLOCK)
               ON stq.QuestionId = sra.QuestionId
              AND stq.SurveyId   = ' + CAST(@SurveyId AS VARCHAR(10)) + N'
              AND stq.IsDeleted  = 0
        INNER JOIN dbo.Question q WITH (NOLOCK)
               ON q.QuestionId = stq.QuestionId
              AND q.IsDeleted  = 0
        LEFT JOIN  dbo.Code     qt WITH (NOLOCK) ON qt.CodeId    = q.QuestionTypeId
        LEFT JOIN  dbo.Response r  WITH (NOLOCK) ON r.ResponseId = sra.ResponseId AND r.IsDeleted = 0
        WHERE lr.rn = 1
          AND (NOT EXISTS (SELECT 1 FROM @Entities) OR lr.PersonEntityId IN (SELECT EntityId FROM @Entities))

        UNION ALL

        -- Part 2: one row per PersonEntityId with metadata but no answer data.
        -- Ensures the PIVOT includes a row for every respondent even if all answers are NULL.
        SELECT lr.SurveyId, lr.EventId, lr.PersonId, lr.PersonEntityId,
               NULL AS QuestionName,
               NULL AS ResponseValue
        FROM   LatestResponse lr
        WHERE  lr.rn = 1
          AND (NOT EXISTS (SELECT 1 FROM @Entities) OR lr.PersonEntityId IN (SELECT EntityId FROM @Entities))
    ) AS j
    PIVOT (
        MAX(ResponseValue)
        FOR QuestionName IN (' + STUFF(REPLACE(@columns, ', p.[', ',['), 1, 1, '') + N')
    ) AS p
    ORDER BY p.PersonEntityId;';

    EXEC sp_executesql @sql,
                       N'@Entities dbo.EntityUDT READONLY, @EventId INT',
                       @Entities, @EventId;
END
GO

SET NOEXEC OFF;
GO

IF OBJECT_ID(N'[dbo].[SurveyPersonDataDump]') IS NOT NULL SET NOEXEC ON;
GO

CREATE PROCEDURE [dbo].[SurveyPersonDataDump]
    (
      @SurveyId INT ,
      @PersonIds dbo.PersonIdUDT READONLY
    )
AS
    BEGIN

        SET NOCOUNT ON

		DECLARE @sql NVARCHAR(MAX)

        DECLARE @DepartmentId INT
		DECLARE @SurveyAssignmentTypeId INT
		DECLARE @SurveyYear INT

		SELECT	@DepartmentId = s.DepartmentId,
				@SurveyAssignmentTypeId = s.SurveyAssignmentTypeId
        FROM Survey s WITH (NOLOCK)
		WHERE s.SurveyId = @SurveyId
		AND s.IsDeleted = 0

        DECLARE @Questions TABLE
            (
              QuestionName VARCHAR(128) , -- Due to QUOTENAME Length Limitation of 128 Characters
              QuestionOrder INT
            )


		INSERT  INTO @Questions
		SELECT  CONVERT(VARCHAR(128), q.[Name]) 'QuestionName', -- Due to QUOTENAME Length Limitation of 128 Characters
				CONVERT(INT, st.QuestionOrder) 'QuestionOrder'
		FROM    dbo.SurveyTemplate st WITH (NOLOCK)
		INNER JOIN dbo.Question q WITH (NOLOCK) ON st.QuestionId = q.QuestionId
		WHERE  st.SurveyId = @SurveyId AND st.IsDeleted = 0 AND q.IsDeleted = 0
		ORDER BY st.QuestionOrder ASC

		/*
		--USING CURSOR FOR ORDER BY

		DECLARE @QuestionName NVARCHAR(MAX)
		DECLARE @QuestionOrder INT

		DECLARE db_cursor CURSOR FOR
		SELECT  CONVERT(NVARCHAR(128), q.[Name]) 'QuestionName', -- Due to QUOTENAME Length Limitation of 128 Characters
				CONVERT(INT, st.QuestionOrder) 'QuestionOrder'
		FROM    dbo.SurveyTemplate st WITH (NOLOCK)
		INNER JOIN dbo.Question q WITH (NOLOCK) ON st.QuestionId = q.QuestionId
		WHERE  st.SurveyId = @SurveyId AND st.IsDeleted = 0 AND q.IsDeleted = 0
		ORDER BY st.QuestionOrder ASC


		OPEN db_cursor
		FETCH NEXT FROM db_cursor INTO @QuestionName, @QuestionOrder

		WHILE @@FETCH_STATUS = 0
		BEGIN

			INSERT INTO @Questions VALUES (@QuestionName, @QuestionOrder)

			FETCH NEXT FROM db_cursor INTO @QuestionName, @QuestionOrder
		END

		CLOSE db_cursor
		DEALLOCATE db_cursor
		*/

        DECLARE @columns NVARCHAR(MAX), @selectcolumns NVARCHAR(MAX);

		SET @columns = N''
        SELECT  @columns += N', p.' + QUOTENAME(QuestionName)
        FROM    ( SELECT    QuestionName
                  FROM      @Questions
                ) AS x

        SET @selectcolumns = N'' ;
        SELECT  @selectcolumns += N', COALESCE(p.' + QUOTENAME(QuestionName)
                + ', '''') ' + QUOTENAME(QuestionName)
        FROM    ( SELECT    QuestionName
                  FROM      @Questions
                ) AS x

		SET @sql = N'

		SELECT  p.PersonId,
				p.PersonEntityId, '

		SET @sql = @sql + N'
				' + STUFF(@selectcolumns, 1, 2, '')
			+ '
		FROM
		(
			SELECT	ee.PersonId,
					sr.PersonEntityId, '

		SET @sql = @sql + N'
				q.[Name] AS ''QuestionName'',
				[dbo].[GetResponseValue](q.QuestionId, q.QuestionTypeId, sra.ResponseId, r.[Name], sra.[Value]) ''ResponseValue''
		FROM    dbo.Survey s WITH (NOLOCK)
				INNER JOIN dbo.SurveyTemplate st WITH (NOLOCK) ON s.SurveyId = st.SurveyId AND st.IsDeleted = 0
				LEFT OUTER JOIN dbo.SurveyResponse sr WITH (NOLOCK) ON s.SurveyId = sr.SurveyId AND s.SurveyId = ' + CONVERT(VARCHAR(10), @SurveyId) + '  AND sr.IsDeleted = 0
				LEFT OUTER JOIN dbo.SurveyResponseAnswer sra WITH (NOLOCK) ON sr.SurveyResponseId = sra.SurveyResponseId  AND sra.IsDeleted = 0
				LEFT OUTER JOIN dbo.Question q WITH (NOLOCK) ON sra.QuestionId = q.QuestionId AND q.IsDeleted = 0
				LEFT OUTER JOIN dbo.Response r WITH (NOLOCK) ON sra.ResponseId = r.ResponseId AND r.IsDeleted = 0
				RIGHT JOIN @PersonIds ee ON sr.PersonId = ee.PersonId
		) AS j
		PIVOT
		(
			MAX([ResponseValue]) FOR QuestionName IN ('
			+ STUFF(REPLACE(@columns, ', p.[', ',['), 1, 1, '')
			+ ')
		) AS p
		ORDER BY p.PersonId'

		EXEC sp_executesql @sql, N'@PersonIds dbo.PersonIdUDT READONLY', @PersonIds

    END
GO

SET NOEXEC OFF;
GO

IF OBJECT_ID(N'[dbo].[SurveyResponseDataExport]') IS NOT NULL SET NOEXEC ON;
GO

CREATE   PROCEDURE [dbo].[SurveyResponseDataExport]
    @SurveyId          INT,
    @SurveyResponseIds dbo.SurveyResponseIdUDT READONLY
AS
BEGIN
    SET NOCOUNT ON;

    -- -------------------------------------------------------
    -- Validate inputs
    -- -------------------------------------------------------
    IF @SurveyId IS NULL OR @SurveyId <= 0
    BEGIN
        RAISERROR('Invalid SurveyId provided', 16, 1);
        RETURN;
    END

    -- An empty id list must NOT mean "return everything".
    IF NOT EXISTS (SELECT 1 FROM @SurveyResponseIds)
    BEGIN
        RAISERROR('At least one SurveyResponseId must be provided', 16, 1);
        RETURN;
    END

    -- -------------------------------------------------------
    -- Validate survey exists
    -- -------------------------------------------------------
    IF NOT EXISTS (
        SELECT 1 FROM dbo.Survey
        WHERE SurveyId = @SurveyId AND IsDeleted = 0
    )
    BEGIN
        RAISERROR('Survey not found or is deleted', 16, 1);
        RETURN;
    END

    -- -------------------------------------------------------
    -- The requested responses that actually belong to this survey.
    -- No latest-per-person collapse: the caller named exact ids.
    -- -------------------------------------------------------
    ;WITH RequestedResponse AS
    (
        SELECT sr.SurveyResponseId,
               sr.SurveyId,
               sr.EventId,
               sr.PersonId,
               sr.PersonEntityId,
               sr.Created   AS SubmittedAt,
               sr.CreatedBy AS SubmittedByPersonId
        FROM dbo.SurveyResponse sr
        WHERE sr.SurveyId  = @SurveyId
          AND sr.IsDeleted = 0
          AND EXISTS (SELECT 1
                      FROM   @SurveyResponseIds i
                      WHERE  i.SurveyResponseId = sr.SurveyResponseId)
    ),
    -- The survey's live questions, in presentation order.
    SurveyQuestion AS
    (
        SELECT st.QuestionOrder,
               q.QuestionId,
               q.Name AS QuestionText,
               qt.Name AS TypeCode
        FROM dbo.SurveyTemplate st
        INNER JOIN dbo.Question q
                ON q.QuestionId = st.QuestionId
               AND q.IsDeleted  = 0
        LEFT JOIN dbo.Code qt
               ON qt.CodeId = q.QuestionTypeId
        WHERE st.SurveyId  = @SurveyId
          AND st.IsDeleted = 0
          AND q.Name IS NOT NULL
    )
    SELECT rr.SurveyResponseId,
           rr.SurveyId,
           rr.EventId,
           rr.PersonId,
           rr.PersonEntityId,
           rr.SubmittedAt,
           rr.SubmittedByPersonId,
           sq.QuestionId,
           sq.QuestionText,
           sq.TypeCode,
           -- Display text for the answer. Mirrors what the UI rendered:
           -- option names for option-backed questions, the entity name for
           -- the geo drop downs, and the raw value for free text.
           CASE
               WHEN sq.QuestionId IS NULL THEN NULL
               WHEN sq.TypeCode = 'Multiple CheckBox' AND COALESCE(a.Value, '') <> '' THEN
                   COALESCE((SELECT STRING_AGG(CONVERT(NVARCHAR(MAX), r2.Name), ', ')
                                    WITHIN GROUP (ORDER BY r2.ResponseId)
                             FROM   dbo.Response r2
                             INNER JOIN STRING_SPLIT(a.Value, ',') ss
                                     ON r2.ResponseId = TRY_CAST(ss.value AS INT)
                             WHERE  r2.IsDeleted = 0), '')
               WHEN sq.TypeCode IN ('Center Drop Down', 'Zone Drop Down')
                AND a.ResponseId IS NOT NULL THEN
                   COALESCE((SELECT me.EntityName
                             FROM   dbo.MisEntity me
                             WHERE  me.EntityId = a.ResponseId), '')
               WHEN COALESCE(r.Name, '') = '' AND a.ResponseId IS NOT NULL THEN
                   CAST(a.ResponseId AS NVARCHAR(50))
               WHEN COALESCE(r.Name, '') <> '' THEN r.Name
               ELSE COALESCE(a.Value, '')
           END AS Value,
           -- Comma separated dbo.Response ids behind the answer, ascending.
           -- The geo drop downs are excluded on purpose: their ResponseId is
           -- a dbo.MisEntity id, not a response option id.
           CASE
               WHEN sq.QuestionId IS NULL THEN NULL
               WHEN sq.TypeCode = 'Multiple CheckBox' AND COALESCE(a.Value, '') <> '' THEN
                   (SELECT STRING_AGG(CONVERT(NVARCHAR(MAX), TRY_CAST(ss.value AS INT)), ',')
                           WITHIN GROUP (ORDER BY TRY_CAST(ss.value AS INT))
                    FROM   STRING_SPLIT(a.Value, ',') ss
                    WHERE  TRY_CAST(ss.value AS INT) IS NOT NULL)
               WHEN sq.TypeCode IN ('Center Drop Down', 'Zone Drop Down') THEN NULL
               WHEN a.ResponseId IS NOT NULL THEN CAST(a.ResponseId AS NVARCHAR(50))
               ELSE NULL
           END AS SelectedOptionIds
    FROM RequestedResponse rr
    -- LEFT JOIN, not CROSS JOIN: a survey with no live questions must still
    -- return its responses rather than drop them from the result set.
    LEFT JOIN SurveyQuestion sq ON 1 = 1
    -- TOP 1 rather than a plain join: the write path upserts one answer row
    -- per question, but a duplicate left over from older data would otherwise
    -- emit the same question twice for one response.
    OUTER APPLY (
        SELECT TOP 1 sra.ResponseId, sra.Value
        FROM   dbo.SurveyResponseAnswer sra
        WHERE  sra.SurveyResponseId = rr.SurveyResponseId
          AND  sra.QuestionId       = sq.QuestionId
          AND  sra.IsDeleted        = 0
        ORDER BY sra.SurveyResponseAnswerId DESC
    ) a
    LEFT JOIN dbo.Response r
           ON r.ResponseId = a.ResponseId
          AND r.IsDeleted  = 0
    ORDER BY rr.SurveyResponseId, sq.QuestionOrder, sq.QuestionId;
END
GO

SET NOEXEC OFF;
GO

