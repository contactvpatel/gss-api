/*
 * GSS survey schema, part 1: table types, tables and indexes (copy of the production schema).
 *
 * Names, types, defaults and constraint names follow production exactly. Reordered so every foreign key target
 * exists first. The schema export wrote an empty 'PRIMARY KEY ()' on five table types (not valid T-SQL); production
 * has a primary key on each, restored here with the key columns read from production's sys.index_columns.
 * Re-runnable: every object is created only when it does not exist yet; existing objects are left untouched.
 */

IF TYPE_ID(N'[dbo].[EntityUDT]') IS NULL
BEGIN
    CREATE TYPE [dbo].[EntityUDT] as table
    (
        EntityId int not null
    );
END;

IF TYPE_ID(N'[dbo].[EventEntityUDT]') IS NULL
BEGIN
    CREATE TYPE [dbo].[EventEntityUDT] as table
    (
        EventId  int not null,
        EntityId int not null,
        primary key (EventId)
    );
END;

IF TYPE_ID(N'[dbo].[EventUDT]') IS NULL
BEGIN
    CREATE TYPE [dbo].[EventUDT] as table
    (
        EventId int not null,
        primary key (EventId)
    );
END;

IF TYPE_ID(N'[dbo].[PersonIdUDT]') IS NULL
BEGIN
    CREATE TYPE [dbo].[PersonIdUDT] as table
    (
        PersonId int not null,
        primary key (PersonId)
    );
END;

IF TYPE_ID(N'[dbo].[SurveyOccurrenceUDT]') IS NULL
BEGIN
    CREATE TYPE [dbo].[SurveyOccurrenceUDT] as table
    (
        SurveyOccurrenceId int not null,
        primary key (SurveyOccurrenceId)
    );
END;

IF TYPE_ID(N'[dbo].[SurveyResponseIdUDT]') IS NULL
BEGIN
    CREATE TYPE [dbo].[SurveyResponseIdUDT] as table
    (
        SurveyResponseId int not null,
        primary key (SurveyResponseId)
    );
END;

IF OBJECT_ID(N'[dbo].[CodeGroup]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[CodeGroup]
    (
        CodeGroupId   int identity
            constraint PK_CodeGroup
                primary key,
        Name          varchar(100)                                  not null,
        IsDeleted     bit                                           not null,
        Created       datetime
            constraint DF__CodeGroup__Created default getdate()     not null,
        CreatedBy     int                                           not null,
        LastUpdated   datetime
            constraint DF__CodeGroup__LastUpdated default getdate() not null,
        LastUpdatedBy int                                           not null
    );
END;

IF OBJECT_ID(N'[dbo].[Code]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[Code]
    (
        CodeId        int identity
            constraint PK_Code
                primary key,
        Name          varchar(200)                             not null,
        CodeGroupId   int                                      not null
            constraint FK_Code_CodeGroup
                REFERENCES [dbo].[CodeGroup],
        DisplayOrder  int                                      not null,
        IsDeleted     bit                                      not null,
        Created       datetime
            constraint DF__Code__Created default getdate()     not null,
        CreatedBy     int                                      not null,
        LastUpdated   datetime
            constraint DF__Code__LastUpdated default getdate() not null,
        LastUpdatedBy int                                      not null
    );
END;

IF OBJECT_ID(N'[dbo].[MisEntity]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[MisEntity]
    (
        EntityId                 int identity
            constraint PK_Global_Entity_EntityId
                primary key,
        DivisionId               int                                  not null,
        EntityStructureId        int                                  not null,
        EntityName               varchar(64)                          not null,
        ParentEntityId           int,
        EntityCode               varchar(16),
        DivisionGeoLevelId       int                                  not null,
        Geofens                  nvarchar(max),
        IsActive                 bit                                  not null,
        AddressId                int,
        Phone                    nvarchar(20),
        Fax                      nvarchar(20),
        Email                    nvarchar(64),
        Website                  nvarchar(100),
        OpeningDate              date,
        OpeningDate2             date,
        DefaultImage             nvarchar(100),
        Created                  datetime,
        CreatedBy                int,
        CreatedApplicationId     int,
        LastUpdated              datetime,
        LastUpdatedBy            int,
        LastUpdatedApplicationId int,
        TimeZone                 varchar(4),
        EntityUUID               uniqueidentifier
            constraint DF__Entity__EntityUU__5F7E2DAC default newid() not null,
        HierarchyId              varchar(256),
        HierarchyName            varchar(1000),
        RHierarchyId             varchar(256),
        RHierarchyName           varchar(1000)
    );
END;

IF OBJECT_ID(N'[dbo].[Question]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[Question]
    (
        QuestionId       int identity
            constraint PK_Question
                primary key,
        Name             nvarchar(512)                             not null,
        QuestionTypeId   int                                       not null,
        DepartmentId     int                                       not null,
        IsDeleted        bit                                       not null,
        Created          datetime
            constraint DF__Question__Created default getdate()     not null,
        CreatedBy        int                                       not null,
        LastUpdated      datetime
            constraint DF__Question__LastUpdated default getdate() not null,
        LastUpdatedBy    int                                       not null,
        LanguageMetadata nvarchar(max)
    );
END;

IF OBJECT_ID(N'[dbo].[RegularExpression]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[RegularExpression]
    (
        RegularExpressionId int identity
            constraint PK_RegularExpression
                primary key,
        Name                varchar(100)                                    not null,
        Description         varchar(500),
        Pattern             varchar(500)                                    not null,
        ValidationMessage   nvarchar(500)                                   not null,
        IsDeleted           bit                                             not null,
        Created             datetime
            constraint DF__RegularExpression__Created default getdate()     not null,
        CreatedBy           int                                             not null,
        LastUpdated         datetime
            constraint DF__RegularExpression__LastUpdated default getdate() not null,
        LastUpdatedBy       int                                             not null,
        LanguageMetadata    nvarchar(max)
    );
END;

IF OBJECT_ID(N'[dbo].[Response]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[Response]
    (
        ResponseId       int identity
            constraint PK_Response
                primary key,
        Name             nvarchar(512)                             not null,
        DepartmentId     int                                       not null,
        IsDeleted        bit                                       not null,
        Created          datetime
            constraint DF__Response__Created default getdate()     not null,
        CreatedBy        int                                       not null,
        LastUpdated      datetime
            constraint DF__Response__LastUpdated default getdate() not null,
        LastUpdatedBy    int                                       not null,
        LanguageMetadata nvarchar(max)
    );
END;

IF OBJECT_ID(N'[dbo].[QuestionResponse]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[QuestionResponse]
    (
        QuestionResponseId int identity
            constraint PK_QuestionResponse
                primary key,
        QuestionId         int                                      not null
            constraint FK_QuestionResponse_Question
                REFERENCES [dbo].[Question],
        ResponseId         int                                      not null
            constraint FK_QuestionResponse_Response
                REFERENCES [dbo].[Response],
        DisplayOrder       int                                      not null,
        IsDeleted          bit                                      not null,
        Created            datetime
            constraint DF__QuestionR__Created default getdate()     not null,
        CreatedBy          int                                      not null,
        LastUpdated        datetime
            constraint DF__QuestionR__LastUpdated default getdate() not null,
        LastUpdatedBy      int                                      not null
    );
END;

IF OBJECT_ID(N'[dbo].[Section]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[Section]
    (
        SectionId        int identity
            constraint PK_Section
                primary key,
        Name             nvarchar(250)                            not null,
        Description      nvarchar(1000),
        DepartmentId     int                                      not null,
        IsDeleted        bit                                      not null,
        Created          datetime
            constraint DF__Section__Created default getdate()     not null,
        CreatedBy        int                                      not null,
        LastUpdated      datetime
            constraint DF__Section__LastUpdated default getdate() not null,
        LastUpdatedBy    int                                      not null,
        LanguageMetadata nvarchar(max)
    );
END;

IF OBJECT_ID(N'[dbo].[SurveyType]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[SurveyType]
    (
        SurveyTypeId  int identity
            constraint PK_SurveyType
                primary key,
        Name          varchar(250)                                   not null,
        Description   varchar(250),
        DepartmentId  int                                            not null,
        IsDeleted     bit                                            not null,
        Created       datetime
            constraint DF__SurveyType__Created default getdate()     not null,
        CreatedBy     int                                            not null,
        LastUpdated   datetime
            constraint DF__SurveyType__LastUpdated default getdate() not null,
        LastUpdatedBy int                                            not null
    );
END;

IF OBJECT_ID(N'[dbo].[SurveySubType]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[SurveySubType]
    (
        SurveySubTypeId int identity
            constraint PK_SurveySubType
                primary key,
        SurveyTypeId    int                                             not null
            constraint FK_SurveySubType_SurveyType
                REFERENCES [dbo].[SurveyType],
        Name            varchar(200)                                    not null,
        Description     varchar(500),
        IsDeleted       bit                                             not null,
        Created         datetime
            constraint DF__SurveySubType__Created default getdate()     not null,
        CreatedBy       int                                             not null,
        LastUpdated     datetime
            constraint DF__SurveySubType__LastUpdated default getdate() not null,
        LastUpdatedBy   int                                             not null
    );
END;

IF OBJECT_ID(N'[dbo].[Survey]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[Survey]
    (
        SurveyId                               int identity
            constraint PK_Survey
                primary key,
        Name                                   nvarchar(250)     not null,
        Description                            nvarchar(512)     not null,
        SurveySubTypeId                        int               not null
            constraint FK_Survey_SurveySubType
                REFERENCES [dbo].[SurveySubType],
        DepartmentId                           int               not null,
        SurveyAssignmentTypeId                 int               not null,
        IsActive                               bit               not null,
        IsDeleted                              bit               not null,
        Created                                datetime
            constraint DF__Survey__Created default getdate()     not null,
        CreatedBy                              int               not null,
        LastUpdated                            datetime
            constraint DF__Survey__LastUpdated default getdate() not null,
        LastUpdatedBy                          int               not null,
        SurveyAnonymousTypeId                  int               not null,
        EnableMultiLanguage                    bit default 0     not null,
        PrimaryLanguageId                      int,
        LanguageMetadata                       nvarchar(max),
        AllowDeletedQuestionResponseInDataDump bit default 0     not null
    );
END;

IF OBJECT_ID(N'[dbo].[SurveyAssignment]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[SurveyAssignment]
    (
        SurveyAssignmentId int identity
            constraint PK_SurveyAssignment
                primary key,
        SurveyId           int                                           not null
            constraint FK_SurveyAssignment_Survey
                REFERENCES [dbo].[Survey],
        GeoLevelId         int                                           not null,
        EntityId           int                                           not null,
        SurveyOwnerTypeId  int                                           not null,
        PositionId         int                                           not null,
        PersonId           int,
        IsDeleted          bit                                           not null,
        Created            datetime
            constraint DF_SurveyAssignment_Created default getdate()     not null,
        CreatedBy          int                                           not null,
        LastUpdated        datetime
            constraint DF_SurveyAssignment_LastUpdated default getdate() not null,
        LastUpdatedBy      int                                           not null
    );
END;

IF OBJECT_ID(N'[dbo].[SurveyAssignmentOwner]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[SurveyAssignmentOwner]
    (
        SurveyAssignmentOwnerId int identity
            constraint PK_SurveyAssignmentOwner
                primary key,
        SurveyAssignmentId      int                                           not null
            constraint FK_SurveyAssignmentOwner_SurveyAssignment
                REFERENCES [dbo].[SurveyAssignment],
        SurveyOwnerTypeId       int                                           not null,
        PositionId              int                                           not null,
        PersonId                int,
        IsDeleted               bit                                           not null,
        Created                 datetime
            constraint DF_SurveyAssignmentOwner_Created default getdate()     not null,
        CreatedBy               int                                           not null,
        LastUpdated             datetime
            constraint DF_SurveyAssignmentOwner_LastUpdated default getdate() not null,
        LastUpdatedBy           int                                           not null
    );
END;

IF OBJECT_ID(N'[dbo].[SurveyEntity]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[SurveyEntity]
    (
        SurveyEntityId int identity
            constraint PK_SurveyEntity
                primary key,
        SurveyId       int                                             not null
            constraint FK_SurveyEntity_Survey
                REFERENCES [dbo].[Survey],
        GeoLevelId     int                                             not null,
        EntityTypeId   int,
        EntityId       int,
        IsDeleted      bit                                             not null,
        Created        datetime
            constraint DF__SurveyEntity__Created default getdate()     not null,
        CreatedBy      int                                             not null,
        LastUpdated    datetime
            constraint DF__SurveyEntity__LastUpdated default getdate() not null,
        LastUpdatedBy  int                                             not null
    );
END;

IF OBJECT_ID(N'[dbo].[SurveyFieldRule]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[SurveyFieldRule]
    (
        SurveyFieldRuleId int identity
            constraint PK_SurveyFieldRule
                primary key,
        SurveyId          int                                             not null
            constraint FK_SurveyFieldRule_Survey
                REFERENCES [dbo].[Survey],
        Name              varchar(50)                                     not null,
        LogicalOperatorId int                                             not null,
        IsDeleted         bit                                             not null,
        Created           datetime
            constraint DF__SurveyFieldRule__Created default getdate()     not null,
        CreatedBy         int                                             not null,
        LastUpdated       datetime
            constraint DF__SurveyFieldRule__LastUpdated default getdate() not null,
        LastUpdatedBy     int                                             not null
    );
END;

IF OBJECT_ID(N'[dbo].[SurveyFieldRuleAction]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[SurveyFieldRuleAction]
    (
        SurveyFieldRuleActionId int identity
            constraint PK_SurveyFieldRuleAction
                primary key,
        SurveyFieldRuleId       int                                             not null
            constraint FK_SurveyFieldRuleAction_SurveyFieldRule
                REFERENCES [dbo].[SurveyFieldRule],
        ActionId                int                                             not null,
        QuestionId              int                                             not null
            constraint FK_SurveyFieldRuleAction_Question
                REFERENCES [dbo].[Question],
        IsDeleted               bit                                             not null,
        Created                 datetime
            constraint DF__SurveyFieldRuleAction__Created default getdate()     not null,
        CreatedBy               int                                             not null,
        LastUpdated             datetime
            constraint DF__SurveyFieldRuleAction__LastUpdated default getdate() not null,
        LastUpdatedBy           int                                             not null
    );
END;

IF OBJECT_ID(N'[dbo].[SurveyFieldRuleCondition]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[SurveyFieldRuleCondition]
    (
        SurveyFieldRuleConditionId int identity
            constraint PK_SurveyFieldRuleCondition
                primary key,
        SurveyFieldRuleId          int                                             not null
            constraint FK_SurveyFieldRuleCondition_SurveyFieldRule
                REFERENCES [dbo].[SurveyFieldRule],
        QuestionId                 int                                             not null
            constraint FK_SurveyFieldRuleCondition_Question
                REFERENCES [dbo].[Question],
        ComparisonOperatorId       int                                             not null,
        ResponseId                 int
            constraint FK_SurveyFieldRuleCondition_Response
                REFERENCES [dbo].[Response],
        ResponseValue              varchar(500),
        IsDeleted                  bit                                             not null,
        Created                    datetime
            constraint DF__SurveyFieldRuleCondition__Created default getdate()     not null,
        CreatedBy                  int                                             not null,
        LastUpdated                datetime
            constraint DF__SurveyFieldRuleCondition__LastUpdated default getdate() not null,
        LastUpdatedBy              int                                             not null
    );
END;

IF OBJECT_ID(N'[dbo].[SurveyOccurrence]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[SurveyOccurrence]
    (
        SurveyOccurrenceId  int identity
            constraint PK_SurveyOccurance
                primary key,
        SurveyAssignmentId  int                                            not null
            constraint FK_SurveyOccurrence_SurveyAssignment
                REFERENCES [dbo].[SurveyAssignment],
        SurveyEndDate       date                                           not null,
        SurveyDueDate       date                                           not null,
        SurveySubmittedDate datetime,
        IsDeleted           bit                                            not null,
        Created             datetime
            constraint DF__SurveyOccurrence__Created default getdate()     not null,
        CreatedBy           int                                            not null,
        LastUpdated         datetime
            constraint DF__SurveyOccurrence__LastUpdated default getdate() not null,
        LastUpdatedBy       int                                            not null
    );
END;

IF OBJECT_ID(N'[dbo].[SurveyOwner]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[SurveyOwner]
    (
        SurveyOwnerId     int identity
            constraint PK_SurveyOwner
                primary key,
        SurveyId          int                                       not null
            constraint FK_SurveyOwner_Survey
                REFERENCES [dbo].[Survey],
        SurveyOwnerTypeId int                                       not null,
        RoleId            int                                       not null,
        IsDeleted         bit                                       not null,
        Created           datetime
            constraint DF_SurveyOwner_Created default getdate()     not null,
        CreatedBy         int                                       not null,
        LastUpdated       datetime
            constraint DF_SurveyOwner_LastUpdated default getdate() not null,
        LastUpdatedBy     int                                       not null
    );
END;

IF OBJECT_ID(N'[dbo].[SurveyResponse]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[SurveyResponse]
    (
        SurveyResponseId   int identity
            constraint PK_SurveyResponse
                primary key,
        SurveyId           int                                                             not null
            constraint FK_SurveyResponse_Survey
                REFERENCES [dbo].[Survey],
        EventId            int,
        GeoLevelId         int,
        EntityId           int,
        DepartmentId       int,
        RoleId             int,
        PositionId         int,
        SurveyOccurrenceId int
            constraint FK_SurveyResponse_SurveyOccurrence
                REFERENCES [dbo].[SurveyOccurrence],
        IsDeleted          bit                                                             not null,
        Created            datetime
            constraint DF__SurveyResponse__Created default getdate()                       not null,
        CreatedBy          int                                                             not null,
        LastUpdated        datetime
            constraint DF__SurveyResponse__LastUpdated default getdate()                   not null,
        LastUpdatedBy      int                                                             not null,
        ApplicationId      uniqueidentifier default 'E7EFE0E4-131F-41A7-B608-CF1A4060A9FE' not null,
        PersonId           int,
        PersonEntityId     int
    );
END;

IF OBJECT_ID(N'[dbo].[SurveyResponseAnswer]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[SurveyResponseAnswer]
    (
        SurveyResponseAnswerId int identity
            constraint PK_SurveyResponseAnswer
                primary key,
        SurveyResponseId       int                                             not null
            constraint FK_SurveyResponseAnswer_SurveyResponse
                REFERENCES [dbo].[SurveyResponse],
        QuestionId             int                                             not null
            constraint FK_SurveyResponseAnswer_Question
                REFERENCES [dbo].[Question],
        ResponseId             int,
        Value                  nvarchar(max),
        IsDeleted              bit                                             not null,
        Created                datetime
            constraint DF__SurveyResponseAnswer__Created default getdate()     not null,
        CreatedBy              int                                             not null,
        LastUpdated            datetime
            constraint DF__SurveyResponseAnswer__LastUpdated default getdate() not null,
        LastUpdatedBy          int                                             not null
    );
END;

IF OBJECT_ID(N'[dbo].[SurveySchedule]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[SurveySchedule]
    (
        SurveyScheduleId            int identity
            constraint PK_SurveySchedule
                primary key,
        SurveyId                    int                                          not null
            constraint FK_SurveySchedule_Survey
                REFERENCES [dbo].[Survey],
        GeoLevelId                  int                                          not null,
        StartDate                   date                                         not null,
        EndDate                     date                                         not null,
        SurveyFrequencyTypeId       int                                          not null,
        AllowOnDemandSurveyCreation bit
            constraint DF__SurveySchedule__AllowOnDemandSurveyCreation default 0 not null,
        IsDeleted                   bit                                          not null,
        Created                     datetime
            constraint DF__SurveySchedule__Created default getdate()             not null,
        CreatedBy                   int                                          not null,
        LastUpdated                 datetime
            constraint DF__SurveySchedule__LastUpdated default getdate()         not null,
        LastUpdatedBy               int                                          not null
    );
END;

IF OBJECT_ID(N'[dbo].[SurveyTemplate]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[SurveyTemplate]
    (
        SurveyTemplateId int identity
            constraint PK_SurveyTemplate
                primary key,
        SurveyId         int                                             not null
            constraint FK_SurveyTemplate_Survey
                REFERENCES [dbo].[Survey],
        QuestionId       int                                             not null
            constraint FK_SurveyTemplate_Question
                REFERENCES [dbo].[Question],
        IsMandatory      bit                                             not null,
        IsConditional    bit                                             not null,
        QuestionOrder    int                                             not null,
        Remarks          varchar(250),
        SectionId        int
            constraint FK_SurveyTemplate_Section
                REFERENCES [dbo].[Section],
        IsDeleted        bit                                             not null,
        Created          datetime
            constraint DF__SurveyTemplate__Created default getdate()     not null,
        CreatedBy        int                                             not null,
        LastUpdated      datetime
            constraint DF__SurveyTemplate__LastUpdated default getdate() not null,
        LastUpdatedBy    int                                             not null
    );
END;

IF OBJECT_ID(N'[dbo].[SurveyTemplateRegularExpression]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[SurveyTemplateRegularExpression]
    (
        SurveyTemplateRegularExpressionId int identity
            constraint PK_SurveyTemplateRegularExpression
                primary key,
        SurveyTemplateId                  int                                             not null
            constraint FK_SurveyTemplateRegularExpression_SurveyTemplate
                REFERENCES [dbo].[SurveyTemplate],
        RegularExpressionId               int                                             not null
            constraint FK_SurveyTemplateRegularExpression_RegularExpression
                REFERENCES [dbo].[RegularExpression],
        ValidationMessage                 nvarchar(500)                                   not null,
        IsDeleted                         bit                                             not null,
        Created                           datetime
            constraint DF__SurveyTemplateRegularExpression__Created default getdate()     not null,
        CreatedBy                         int                                             not null,
        LastUpdated                       datetime
            constraint DF__SurveyTemplateRegularExpression__LastUpdated default getdate() not null,
        LastUpdatedBy                     int                                             not null
    );
END;

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Code_CodeGroupId' AND object_id = OBJECT_ID(N'[dbo].[Code]'))
BEGIN
    CREATE INDEX [IX_Code_CodeGroupId] ON [dbo].[Code] (CodeGroupId);
END;

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_QuestionResponse_QuestionId' AND object_id = OBJECT_ID(N'[dbo].[QuestionResponse]'))
BEGIN
    CREATE INDEX [IX_QuestionResponse_QuestionId] ON [dbo].[QuestionResponse] (QuestionId);
END;

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_QuestionResponse_ResponseId' AND object_id = OBJECT_ID(N'[dbo].[QuestionResponse]'))
BEGIN
    CREATE INDEX [IX_QuestionResponse_ResponseId] ON [dbo].[QuestionResponse] (ResponseId);
END;

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Survey_SurveySubTypeId' AND object_id = OBJECT_ID(N'[dbo].[Survey]'))
BEGIN
    CREATE INDEX [IX_Survey_SurveySubTypeId] ON [dbo].[Survey] (SurveySubTypeId);
END;

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_SurveyFieldRule_SurveyId' AND object_id = OBJECT_ID(N'[dbo].[SurveyFieldRule]'))
BEGIN
    CREATE INDEX [IX_SurveyFieldRule_SurveyId] ON [dbo].[SurveyFieldRule] (SurveyId);
END;

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_SurveyFieldRuleAction_QuestionId' AND object_id = OBJECT_ID(N'[dbo].[SurveyFieldRuleAction]'))
BEGIN
    CREATE INDEX [IX_SurveyFieldRuleAction_QuestionId] ON [dbo].[SurveyFieldRuleAction] (QuestionId);
END;

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_SurveyFieldRuleAction_SurveyFieldRuleId' AND object_id = OBJECT_ID(N'[dbo].[SurveyFieldRuleAction]'))
BEGIN
    CREATE INDEX [IX_SurveyFieldRuleAction_SurveyFieldRuleId] ON [dbo].[SurveyFieldRuleAction] (SurveyFieldRuleId);
END;

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_SurveyFieldRuleCondition_QuestionId' AND object_id = OBJECT_ID(N'[dbo].[SurveyFieldRuleCondition]'))
BEGIN
    CREATE INDEX [IX_SurveyFieldRuleCondition_QuestionId] ON [dbo].[SurveyFieldRuleCondition] (QuestionId);
END;

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_SurveyFieldRuleCondition_ResponseId' AND object_id = OBJECT_ID(N'[dbo].[SurveyFieldRuleCondition]'))
BEGIN
    CREATE INDEX [IX_SurveyFieldRuleCondition_ResponseId] ON [dbo].[SurveyFieldRuleCondition] (ResponseId);
END;

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_SurveyFieldRuleCondition_SurveyFieldRuleId' AND object_id = OBJECT_ID(N'[dbo].[SurveyFieldRuleCondition]'))
BEGIN
    CREATE INDEX [IX_SurveyFieldRuleCondition_SurveyFieldRuleId] ON [dbo].[SurveyFieldRuleCondition] (SurveyFieldRuleId);
END;

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_SurveyResponse_SurveyId_EventId_IsDeleted' AND object_id = OBJECT_ID(N'[dbo].[SurveyResponse]'))
BEGIN
    CREATE INDEX [IX_SurveyResponse_SurveyId_EventId_IsDeleted] ON [dbo].[SurveyResponse] (SurveyId, EventId, IsDeleted);
END;

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_SurveyResponse_SurveyId_IsDeleted' AND object_id = OBJECT_ID(N'[dbo].[SurveyResponse]'))
BEGIN
    CREATE INDEX [IX_SurveyResponse_SurveyId_IsDeleted] ON [dbo].[SurveyResponse] (SurveyId, IsDeleted) include (EventId, EntityId);
END;

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_SurveyResponseAnswer_QuestionId' AND object_id = OBJECT_ID(N'[dbo].[SurveyResponseAnswer]'))
BEGIN
    CREATE INDEX [IX_SurveyResponseAnswer_QuestionId] ON [dbo].[SurveyResponseAnswer] (QuestionId);
END;

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_SurveyResponseAnswer_SurveyResponseId' AND object_id = OBJECT_ID(N'[dbo].[SurveyResponseAnswer]'))
BEGIN
    CREATE INDEX [IX_SurveyResponseAnswer_SurveyResponseId] ON [dbo].[SurveyResponseAnswer] (SurveyResponseId);
END;

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_SurveySubType_SurveyTypeId' AND object_id = OBJECT_ID(N'[dbo].[SurveySubType]'))
BEGIN
    CREATE INDEX [IX_SurveySubType_SurveyTypeId] ON [dbo].[SurveySubType] (SurveyTypeId);
END;

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_SurveyTemplate_QuestionId' AND object_id = OBJECT_ID(N'[dbo].[SurveyTemplate]'))
BEGIN
    CREATE INDEX [IX_SurveyTemplate_QuestionId] ON [dbo].[SurveyTemplate] (QuestionId);
END;

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_SurveyTemplate_SectionId' AND object_id = OBJECT_ID(N'[dbo].[SurveyTemplate]'))
BEGIN
    CREATE INDEX [IX_SurveyTemplate_SectionId] ON [dbo].[SurveyTemplate] (SectionId);
END;

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_SurveyTemplate_SurveyId' AND object_id = OBJECT_ID(N'[dbo].[SurveyTemplate]'))
BEGIN
    CREATE INDEX [IX_SurveyTemplate_SurveyId] ON [dbo].[SurveyTemplate] (SurveyId);
END;

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_SurveyTemplateRegularExpression_RegularExpressionId' AND object_id = OBJECT_ID(N'[dbo].[SurveyTemplateRegularExpression]'))
BEGIN
    CREATE INDEX [IX_SurveyTemplateRegularExpression_RegularExpressionId] ON [dbo].[SurveyTemplateRegularExpression] (RegularExpressionId);
END;

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_SurveyTemplateRegularExpression_SurveyTemplateId' AND object_id = OBJECT_ID(N'[dbo].[SurveyTemplateRegularExpression]'))
BEGIN
    CREATE INDEX [IX_SurveyTemplateRegularExpression_SurveyTemplateId] ON [dbo].[SurveyTemplateRegularExpression] (SurveyTemplateId);
END;
