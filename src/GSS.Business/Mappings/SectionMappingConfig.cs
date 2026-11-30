using GSS.Business.DTOs;
using GSS.Business.Helpers;
using GSS.Core.Entities;
using Mapster;

namespace GSS.Business.Mappings;

/// <summary>
/// Mapster maps for <see cref="Section"/>. The identity property is server-owned, like the base members.
/// </summary>
public class SectionMappingConfig : IRegister
{
    /// <inheritdoc />
    public void Register(TypeAdapterConfig config)
    {
        config.NewConfig<Section, SectionDto>()
            .Map(d => d.Translations, s => SectionTranslations.Parse(s.LanguageMetadata));

        config.NewConfig<CreateSectionDto, Section>()
            .IgnoreEntityManagedMembers()
            .Ignore(e => e.SectionId)
            .Map(e => e.LanguageMetadata, s => SectionTranslations.Serialize(s.Translations));

        // A null Translations stays null here, which IgnoreNullValues leaves unchanged; {} clears.
        config.NewConfig<UpdateSectionDto, Section>()
            .IgnoreNullValues(true)
            .IgnoreEntityManagedMembers()
            .Ignore(e => e.SectionId)
            .Map(e => e.LanguageMetadata, s => SectionTranslations.Serialize(s.Translations));

        // Translations are copied as they are; strict mode wants the pair registered.
        config.NewConfig<SectionTranslationDto, SectionTranslationDto>();
    }
}
