/*
 * GSS-017: reports read Signature answers as text. The Signature type stores an image (a PNG data URL);
 * vw_ResponseValues and GetResponseValue now show "Signed" for it. Every other type reads exactly as before.
 *
 * Re-runnable (CREATE OR ALTER). Rolling deploys: old pods never store answers of these types, and the legacy app
 * reads the same view and function, so it shows the same text.
 */

CREATE OR ALTER VIEW [dbo].[vw_ResponseValues]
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

            -- GSS-017: readable text for a signature (an image)
            WHEN ct.[Name] = 'Signature' AND COALESCE(sra.[Value], '') <> '' THEN N'Signed'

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

CREATE OR ALTER FUNCTION [dbo].[GetResponseValue] (@QuestionID INT, @QuestionTypeId INT, @ResponseId INT, @Response VARCHAR(250), @Value NVARCHAR(MAX))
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
	ELSE IF @QuestionTypeValue = 'Signature' AND COALESCE(@Value, '') <> ''
	BEGIN

		SET @ResponseValue = N'Signed'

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
