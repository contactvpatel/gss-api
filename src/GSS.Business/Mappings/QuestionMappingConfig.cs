using GSS.Business.DTOs;
using GSS.Business.Helpers;
using GSS.Core.Entities;
using GSS.Core.Models;
using Mapster;

namespace GSS.Business.Mappings;

/// <summary>
/// Mapster maps for <see cref="Question"/> and the question type list. The identity property is server-owned, like the base members.
/// </summary>
public class QuestionMappingConfig : IRegister
{
    /// <inheritdoc />
    public void Register(TypeAdapterConfig config)
    {
        config.NewConfig<Question, QuestionDto>()
            .Map(d => d.Translations, s => QuestionTranslations.Parse(s.LanguageMetadata))
            .Map(d => d.Settings, s => QuestionSettings.Parse(s.Settings));

        config.NewConfig<CreateQuestionDto, Question>()
            .IgnoreEntityManagedMembers()
            .Ignore(e => e.QuestionId)
            .Map(e => e.LanguageMetadata, s => QuestionTranslations.Serialize(s.Translations))
            .Map(e => e.Settings, s => QuestionSettings.Serialize(s.Settings));

        // A null Translations stays null here, which IgnoreNullValues leaves unchanged; {} clears.
        config.NewConfig<UpdateQuestionDto, Question>()
            .IgnoreNullValues(true)
            .IgnoreEntityManagedMembers()
            .Ignore(e => e.QuestionId)
            .Map(e => e.LanguageMetadata, s => QuestionTranslations.Serialize(s.Translations))
            .Map(e => e.Settings, s => QuestionSettings.Serialize(s.Settings));

        // Translations are copied as they are; strict mode wants the pair registered.
        config.NewConfig<QuestionTranslationDto, QuestionTranslationDto>();
        config.NewConfig<QuestionSettingsDto, QuestionSettingsDto>();

        config.NewConfig<QuestionType, QuestionTypeDto>();
    }
}
