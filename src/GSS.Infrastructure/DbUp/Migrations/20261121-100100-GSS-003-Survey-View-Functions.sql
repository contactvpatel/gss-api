/*
 * GSS survey schema, part 2: view and functions (copy of the production schema).
 *
 * Depends on the tables of part 1.
 * Re-runnable: every object is created only when it does not exist yet; existing objects are left untouched.
 */

IF OBJECT_ID(N'[dbo].[vw_ResponseValues]') IS NOT NULL SET NOEXEC ON;
GO

CREATE    VIEW [dbo].[vw_ResponseValues]
AS
SELECT
	s.SurveyId,
    sr.EventId,
    sr.EntityId,
    q.QuestionId,
    q.QuestionTypeId,
    q.[Name] AS QuestionName,

    -- Inline GetResponseValue logic
    ResponseValue =
        CASE
            -- Multiple CheckBox logic
            WHEN ct.[Name] = 'Multiple CheckBox' AND COALESCE(sra.[Value], '') <> '' THEN
                (
                    SELECT STRING_AGG(RTRIM(LTRIM(r2.[Name])), ', ')
                    FROM dbo.Response r2 WITH (NOLOCK)
                    WHERE r2.ResponseId IN (
                        SELECT TRY_CAST(value AS INT)
                        FROM STRING_SPLIT(sra.[Value], ',')
                    )
                )

            -- Center/Zone Drop Down logic
            WHEN ct.[Name] IN ('Center Drop Down', 'Zone Drop Down')
                 AND sra.ResponseId IS NOT NULL THEN
                (SELECT me.EntityName
                 FROM dbo.MisEntity me WITH (NOLOCK)
                 WHERE me.EntityId = sra.ResponseId)

            -- No Response text but ResponseId present
            WHEN (sra.ResponseId IS NOT NULL AND ISNULL(r.[Name], '') = '') THEN
                CAST(sra.ResponseId AS NVARCHAR(50))

            -- Response text available
            WHEN ISNULL(r.[Name], '') <> '' THEN r.[Name]

            -- Default to raw Value
            ELSE sra.[Value]
        END
FROM dbo.Survey s WITH (NOLOCK)
INNER JOIN dbo.SurveyTemplate st WITH (NOLOCK)
    ON s.SurveyId = st.SurveyId AND st.IsDeleted = 0
LEFT JOIN dbo.SurveyResponse sr WITH (NOLOCK)
    ON s.SurveyId = sr.SurveyId AND sr.IsDeleted = 0
LEFT JOIN dbo.SurveyResponseAnswer sra WITH (NOLOCK)
    ON sr.SurveyResponseId = sra.SurveyResponseId AND sra.IsDeleted = 0
LEFT JOIN dbo.Question q WITH (NOLOCK)
    ON sra.QuestionId = q.QuestionId AND q.IsDeleted = 0
LEFT JOIN dbo.Response r WITH (NOLOCK)
    ON sra.ResponseId = r.ResponseId AND r.IsDeleted = 0
LEFT JOIN dbo.Code ct WITH (NOLOCK)
    ON ct.CodeId = q.QuestionTypeId;
GO

SET NOEXEC OFF;
GO

IF OBJECT_ID(N'[dbo].[Split]') IS NOT NULL SET NOEXEC ON;
GO

--Select * FROM dbo.Split(',','1-test123-UOP,2-test789-KAP,3-test999-AI')
CREATE FUNCTION [dbo].[Split]
    (
      @sep VARCHAR(32) ,
      @s VARCHAR(MAX)
    )
RETURNS @t TABLE ( val VARCHAR(MAX) )
AS
    BEGIN
        DECLARE @xml XML
        SET @XML = N'<root><r>' + REPLACE(@s, @sep, '</r><r>') + '</r></root>'

        INSERT  INTO @t
                ( val
                )
                SELECT  RTRIM(LTRIM(r.value('.', 'VARCHAR(max)'))) AS Item
                FROM    @xml.nodes('//root/r') AS RECORDS ( r )

        RETURN
    END
GO

SET NOEXEC OFF;
GO

IF OBJECT_ID(N'[dbo].[split_string]') IS NOT NULL SET NOEXEC ON;
GO

CREATE FUNCTION [dbo].[split_string]
(
    @in_string VARCHAR(MAX),
    @delimeter VARCHAR(1)
)
RETURNS @list TABLE(tuple VARCHAR(100))
AS
BEGIN
        WHILE LEN(@in_string) > 0
        BEGIN
            INSERT INTO @list(tuple)
            SELECT left(@in_string, charindex(@delimeter, @in_string+',') -1) as tuple

            SET @in_string = stuff(@in_string, 1, charindex(@delimeter, @in_string + @delimeter), '')
        end
    RETURN
END
GO

SET NOEXEC OFF;
GO

IF OBJECT_ID(N'[dbo].[GetResponseValue]') IS NOT NULL SET NOEXEC ON;
GO

CREATE FUNCTION [dbo].[GetResponseValue] (@QuestionID INT, @QuestionTypeId INT, @ResponseId INT, @Response VARCHAR(250), @Value NVARCHAR(MAX))
RETURNS NVARCHAR(MAX)
AS
BEGIN

	DECLARE @ResponseValue NVARCHAR(MAX)
	DECLARE @QuestionTypeValue VARCHAR(100)

	SELECT @QuestionTypeValue = [Name]
	FROM Code WITH (NOLOCK)
	WHERE CodeId = @QuestionTypeId

	IF @QuestionTypeValue = 'Multiple CheckBox' AND COALESCE(@Value, '') <> ''
	BEGIN

		DECLARE @SelectedResponses TABLE ( ResponseId INT )

		INSERT  INTO @SelectedResponses
		( ResponseId )
		SELECT  value
		FROM    STRING_SPLIT(@Value, ',')

		SELECT @ResponseValue = TRIM(STRING_AGG([Name], ', '))
		FROM Response r WITH (NOLOCK)
		JOIN @SelectedResponses sr ON r.ResponseId = sr.ResponseId

	END
	ELSE IF ((@QuestionTypeValue = 'Center Drop Down' OR @QuestionTypeValue = 'Zone Drop Down') AND COALESCE(@ResponseId, '') <> '')
	BEGIN

		SELECT @ResponseValue = EntityName
		FROM dbo.MisEntity WITH (NOLOCK)
		WHERE EntityId = @ResponseId

	END
	ELSE IF COALESCE(@Response, '') = '' AND COALESCE(@ResponseId, '') <> ''
	BEGIN

		SET @ResponseValue = @ResponseId

	END
	ELSE IF COALESCE(@Response, '') <> ''
	BEGIN

		SET @ResponseValue = @Response

	END
	ELSE
	BEGIN

		SET @ResponseValue = @Value

	END

	RETURN @ResponseValue
END
GO

SET NOEXEC OFF;
GO
