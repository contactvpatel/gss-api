using GSS.Business.DTOs;
using GSS.Business.Helpers;
using GSS.Core.Entities;
using Mapster;

namespace GSS.Business.Mappings;

/// <summary>
/// Mapster maps for <see cref="RegularExpression"/>. The identity property is server-owned, like the base members.
/// </summary>
public class RegularExpressionMappingConfig : IRegister
{
    /// <inheritdoc />
    public void Register(TypeAdapterConfig config)
    {
        config.NewConfig<RegularExpression, RegularExpressionDto>()
            .Map(d => d.Translations, s => RegularExpressionTranslations.Parse(s.LanguageMetadata));

        config.NewConfig<CreateRegularExpressionDto, RegularExpression>()
            .IgnoreEntityManagedMembers()
            .Ignore(e => e.RegularExpressionId)
            .Map(e => e.LanguageMetadata, s => RegularExpressionTranslations.Serialize(s.Translations));

        // A null Translations stays null here, which IgnoreNullValues leaves unchanged; {} clears.
        config.NewConfig<UpdateRegularExpressionDto, RegularExpression>()
            .IgnoreNullValues(true)
            .IgnoreEntityManagedMembers()
            .Ignore(e => e.RegularExpressionId)
            .Map(e => e.LanguageMetadata, s => RegularExpressionTranslations.Serialize(s.Translations));

        // Translations are copied as they are; strict mode wants the pair registered.
        config.NewConfig<RegularExpressionTranslationDto, RegularExpressionTranslationDto>();
    }
}
