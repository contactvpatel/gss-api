using GSS.Business.DTOs;
using GSS.Core.Entities;
using Mapster;

namespace GSS.Business.Mappings;

/// <summary>
/// Mapster maps for <see cref="SurveyType"/>. The identity property is server-owned, like the base members.
/// </summary>
public class SurveyTypeMappingConfig : IRegister
{
    /// <inheritdoc />
    public void Register(TypeAdapterConfig config)
    {
        config.NewConfig<SurveyType, SurveyTypeDto>();

        config.NewConfig<CreateSurveyTypeDto, SurveyType>()
            .IgnoreEntityManagedMembers()
            .Ignore(e => e.SurveyTypeId);

        config.NewConfig<UpdateSurveyTypeDto, SurveyType>()
            .IgnoreNullValues(true)
            .IgnoreEntityManagedMembers()
            .Ignore(e => e.SurveyTypeId);
    }
}
