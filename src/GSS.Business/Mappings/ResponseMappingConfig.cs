using GSS.Business.DTOs;
using GSS.Business.Helpers;
using GSS.Core.Entities;
using Mapster;

namespace GSS.Business.Mappings;

/// <summary>
/// Mapster maps for <see cref="Response"/>. The identity property is server-owned, like the base members.
/// </summary>
public class ResponseMappingConfig : IRegister
{
    /// <inheritdoc />
    public void Register(TypeAdapterConfig config)
    {
        config.NewConfig<Response, ResponseDto>()
            .Map(d => d.Translations, s => ResponseTranslations.Parse(s.LanguageMetadata));

        config.NewConfig<CreateResponseDto, Response>()
            .IgnoreEntityManagedMembers()
            .Ignore(e => e.ResponseId)
            .Map(e => e.LanguageMetadata, s => ResponseTranslations.Serialize(s.Translations));

        config.NewConfig<UpdateResponseDto, Response>()
            .IgnoreNullValues(true)
            .IgnoreEntityManagedMembers()
            .Ignore(e => e.ResponseId)
            .Map(e => e.LanguageMetadata, s => ResponseTranslations.Serialize(s.Translations));

        // Translations are copied as they are; strict mode wants the pair registered.
        config.NewConfig<ResponseTranslationDto, ResponseTranslationDto>();
    }
}
