/*
 * GSS-018: question types with a typed answer format. Each is a code of the QuestionTypeId group, added by name when
 * the group has no active or deleted code of that name, so a type an environment already has is left untouched. The
 * identity assigns the CodeId (code and clients match a type by name). Insert-only and re-runnable.
 */

INSERT INTO [dbo].[Code] ([Name], [CodeGroupId], [DisplayOrder], [IsDeleted], [Created], [CreatedBy], [LastUpdated], [LastUpdatedBy])
SELECT 'Number', g.[CodeGroupId], 1, 0, '2026-12-06T00:00:00', 1, '2026-12-06T00:00:00', 1
FROM [dbo].[CodeGroup] g
WHERE g.[Name] = 'QuestionTypeId'
  AND NOT EXISTS (SELECT 1 FROM [dbo].[Code] c WHERE c.[CodeGroupId] = g.[CodeGroupId] AND c.[Name] = 'Number');

INSERT INTO [dbo].[Code] ([Name], [CodeGroupId], [DisplayOrder], [IsDeleted], [Created], [CreatedBy], [LastUpdated], [LastUpdatedBy])
SELECT 'Decimal', g.[CodeGroupId], 1, 0, '2026-12-06T00:00:00', 1, '2026-12-06T00:00:00', 1
FROM [dbo].[CodeGroup] g
WHERE g.[Name] = 'QuestionTypeId'
  AND NOT EXISTS (SELECT 1 FROM [dbo].[Code] c WHERE c.[CodeGroupId] = g.[CodeGroupId] AND c.[Name] = 'Decimal');

INSERT INTO [dbo].[Code] ([Name], [CodeGroupId], [DisplayOrder], [IsDeleted], [Created], [CreatedBy], [LastUpdated], [LastUpdatedBy])
SELECT 'Currency', g.[CodeGroupId], 1, 0, '2026-12-06T00:00:00', 1, '2026-12-06T00:00:00', 1
FROM [dbo].[CodeGroup] g
WHERE g.[Name] = 'QuestionTypeId'
  AND NOT EXISTS (SELECT 1 FROM [dbo].[Code] c WHERE c.[CodeGroupId] = g.[CodeGroupId] AND c.[Name] = 'Currency');

INSERT INTO [dbo].[Code] ([Name], [CodeGroupId], [DisplayOrder], [IsDeleted], [Created], [CreatedBy], [LastUpdated], [LastUpdatedBy])
SELECT 'Email', g.[CodeGroupId], 1, 0, '2026-12-06T00:00:00', 1, '2026-12-06T00:00:00', 1
FROM [dbo].[CodeGroup] g
WHERE g.[Name] = 'QuestionTypeId'
  AND NOT EXISTS (SELECT 1 FROM [dbo].[Code] c WHERE c.[CodeGroupId] = g.[CodeGroupId] AND c.[Name] = 'Email');

INSERT INTO [dbo].[Code] ([Name], [CodeGroupId], [DisplayOrder], [IsDeleted], [Created], [CreatedBy], [LastUpdated], [LastUpdatedBy])
SELECT 'Phone', g.[CodeGroupId], 1, 0, '2026-12-06T00:00:00', 1, '2026-12-06T00:00:00', 1
FROM [dbo].[CodeGroup] g
WHERE g.[Name] = 'QuestionTypeId'
  AND NOT EXISTS (SELECT 1 FROM [dbo].[Code] c WHERE c.[CodeGroupId] = g.[CodeGroupId] AND c.[Name] = 'Phone');

INSERT INTO [dbo].[Code] ([Name], [CodeGroupId], [DisplayOrder], [IsDeleted], [Created], [CreatedBy], [LastUpdated], [LastUpdatedBy])
SELECT 'Date Time', g.[CodeGroupId], 1, 0, '2026-12-06T00:00:00', 1, '2026-12-06T00:00:00', 1
FROM [dbo].[CodeGroup] g
WHERE g.[Name] = 'QuestionTypeId'
  AND NOT EXISTS (SELECT 1 FROM [dbo].[Code] c WHERE c.[CodeGroupId] = g.[CodeGroupId] AND c.[Name] = 'Date Time');

INSERT INTO [dbo].[Code] ([Name], [CodeGroupId], [DisplayOrder], [IsDeleted], [Created], [CreatedBy], [LastUpdated], [LastUpdatedBy])
SELECT 'Signature', g.[CodeGroupId], 1, 0, '2026-12-06T00:00:00', 1, '2026-12-06T00:00:00', 1
FROM [dbo].[CodeGroup] g
WHERE g.[Name] = 'QuestionTypeId'
  AND NOT EXISTS (SELECT 1 FROM [dbo].[Code] c WHERE c.[CodeGroupId] = g.[CodeGroupId] AND c.[Name] = 'Signature');

INSERT INTO [dbo].[Code] ([Name], [CodeGroupId], [DisplayOrder], [IsDeleted], [Created], [CreatedBy], [LastUpdated], [LastUpdatedBy])
SELECT 'Consent', g.[CodeGroupId], 1, 0, '2026-12-06T00:00:00', 1, '2026-12-06T00:00:00', 1
FROM [dbo].[CodeGroup] g
WHERE g.[Name] = 'QuestionTypeId'
  AND NOT EXISTS (SELECT 1 FROM [dbo].[Code] c WHERE c.[CodeGroupId] = g.[CodeGroupId] AND c.[Name] = 'Consent');
