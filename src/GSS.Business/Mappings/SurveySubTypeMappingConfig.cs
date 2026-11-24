using GSS.Business.DTOs;
using GSS.Core.Entities;
using Mapster;

namespace GSS.Business.Mappings;

/// <summary>
/// Mapster maps for <see cref="SurveySubType"/>. The identity property is server-owned, like the base members.
/// </summary>
public class SurveySubTypeMappingConfig : IRegister
{
    /// <inheritdoc />
    public void Register(TypeAdapterConfig config)
    {
        config.NewConfig<SurveySubType, SurveySubTypeDto>();

        config.NewConfig<CreateSurveySubTypeDto, SurveySubType>()
            .IgnoreEntityManagedMembers()
            .Ignore(e => e.SurveySubTypeId, e => e.SurveyTypeName);

        config.NewConfig<UpdateSurveySubTypeDto, SurveySubType>()
            .IgnoreNullValues(true)
            .IgnoreEntityManagedMembers()
            .Ignore(e => e.SurveySubTypeId, e => e.SurveyTypeName);
    }
}
