/*
 * GSS-020: the question type "Reorder Response Options" is named "Ranking", the name every client shows and matches.
 * Renames the code of the QuestionTypeId group in place (its CodeId, and so every question of the type, stays). Runs
 * after GSS-005, which adds the code under its legacy name in a new database. Re-runnable: a renamed code no longer
 * matches.
 */

UPDATE c
SET c.[Name] = 'Ranking', c.[LastUpdated] = GETDATE(), c.[LastUpdatedBy] = 1
FROM [dbo].[Code] c
INNER JOIN [dbo].[CodeGroup] g ON g.[CodeGroupId] = c.[CodeGroupId]
WHERE g.[Name] = 'QuestionTypeId'
  AND c.[Name] = 'Reorder Response Options';
