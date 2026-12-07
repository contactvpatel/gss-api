/*
 * GSS-019: the question type "Reorder Response Options" is named "Ranking" (renamed by the GSS-020 seed, which runs
 * after the reference data that adds it). SurveyDataAnalysis matches its types by name, so it now counts Ranking
 * answers by that name; it is otherwise the GSS-004 copy of production.
 *
 * Re-runnable (CREATE OR ALTER). Released together with the legacy app, gss-api and gss-ui, which match the new name.
 */

CREATE OR ALTER PROCEDURE [dbo].[SurveyDataAnalysis]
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
                                            AND Name IN( 'Multiple CheckBox', 'Ranking' ))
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
