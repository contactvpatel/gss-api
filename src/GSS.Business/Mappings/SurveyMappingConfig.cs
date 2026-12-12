using GSS.Business.DTOs;
using GSS.Core.Entities;
using Mapster;

namespace GSS.Business.Mappings;

/// <summary>
/// Mapster maps for <see cref="Survey"/>. The identity, the active state, the language columns and the joined values are
/// not set by the basic information DTOs.
/// </summary>
public class SurveyMappingConfig : IRegister
{
    /// <inheritdoc />
    public void Register(TypeAdapterConfig config)
    {
        config.NewConfig<Survey, SurveyDto>();

        config.NewConfig<CreateSurveyDto, Survey>()
            .IgnoreEntityManagedMembers()
            .Ignore(e => e.SurveyId, e => e.IsActive, e => e.EnableMultiLanguage, e => e.PrimaryLanguageId, e => e.LanguageMetadata)
            .Ignore(e => e.SurveyTypeId, e => e.SurveySubTypeName, e => e.AssignmentTypeName, e => e.HasShareLinks);

        config.NewConfig<UpdateSurveyDto, Survey>()
            .IgnoreNullValues(true)
            .IgnoreEntityManagedMembers()
            .Ignore(e => e.SurveyId, e => e.IsActive, e => e.EnableMultiLanguage, e => e.PrimaryLanguageId, e => e.LanguageMetadata)
            .Ignore(e => e.SurveyTypeId, e => e.SurveySubTypeName, e => e.AssignmentTypeName, e => e.HasShareLinks);
    }
}
