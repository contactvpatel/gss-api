/* GSS-012: images for survey designs, and one theme name per department. dbo.DesignAsset holds header images,
   background images and logos as bytes (images are few and at most 2 MB; GSS has no blob storage). An image belongs to
   one department, and uploading the same bytes twice in a department stores them once. Both changes are new objects,
   so old pods never read them. */
IF OBJECT_ID(N'[dbo].[DesignAsset]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[DesignAsset]
    (
        [DesignAssetId] int IDENTITY(1, 1) NOT NULL CONSTRAINT [PK_DesignAsset] PRIMARY KEY CLUSTERED,
        [DepartmentId]  int NOT NULL,
        [ContentType]   nvarchar(50) NOT NULL,
        [Sha256]        nvarchar(64) NOT NULL,
        [ByteLength]    int NOT NULL CONSTRAINT [CK_DesignAsset_ByteLength] CHECK ([ByteLength] > 0),
        [Width]         int NOT NULL CONSTRAINT [CK_DesignAsset_Width] CHECK ([Width] > 0),
        [Height]        int NOT NULL CONSTRAINT [CK_DesignAsset_Height] CHECK ([Height] > 0),
        [Content]       varbinary(max) NOT NULL,
        [IsDeleted]     bit NOT NULL,
        [Created]       datetime2(3) NOT NULL,
        [CreatedBy]     int NOT NULL,
        [LastUpdated]   datetime2(3) NOT NULL,
        [LastUpdatedBy] int NOT NULL
    );
END;

/* Same bytes, same image: a retried upload finds the row instead of adding one. */
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_DesignAsset_DepartmentId_Sha256' AND object_id = OBJECT_ID(N'[dbo].[DesignAsset]'))
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [UX_DesignAsset_DepartmentId_Sha256] ON [dbo].[DesignAsset] ([DepartmentId], [Sha256])
        WHERE [IsDeleted] = 0;
END;

/* A department's theme names are unique among its active themes. GSS themes (no department) are added by script. */
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_SurveyTheme_DepartmentId_Name' AND object_id = OBJECT_ID(N'[dbo].[SurveyTheme]'))
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [UX_SurveyTheme_DepartmentId_Name] ON [dbo].[SurveyTheme] ([DepartmentId], [Name])
        WHERE [IsDeleted] = 0 AND [DepartmentId] IS NOT NULL;
END;
