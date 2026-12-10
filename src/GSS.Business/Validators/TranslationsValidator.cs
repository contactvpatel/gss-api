using FluentValidation;

namespace GSS.Business.Validators;

/// <summary>
/// Validates translations by language code. Errors are keyed by the language, so the client sees which translation
/// failed: an unsupported language or a missing translation as <c>Translations[xx]</c>, a field of one as
/// <c>Translations[gu].Name</c>.
/// </summary>
/// <typeparam name="TTranslation">The text of one language.</typeparam>
public abstract class TranslationsValidator<TTranslation> : AbstractValidator<IReadOnlyDictionary<string, TTranslation>>
    where TTranslation : class
{
    /// <summary>Defines the rules.</summary>
    /// <param name="supportedLanguages">The language codes a translation may use.</param>
    /// <param name="unsupportedLanguageMessage">The error for any other language code.</param>
    /// <param name="translationValidator">The rules for the text of one language.</param>
    protected TranslationsValidator(
        IReadOnlyList<string> supportedLanguages, string unsupportedLanguageMessage, IValidator<TTranslation> translationValidator)
    {
        ArgumentNullException.ThrowIfNull(supportedLanguages);
        ArgumentNullException.ThrowIfNull(translationValidator);

        // The entry's key replaces the index, and the empty names keep the key path to Translations[gu].Field.
        RuleForEach<KeyValuePair<string, TTranslation>>(x => x)
            .OverrideIndexer((_, _, entry, _) => $"[{entry.Key}]")
            .ChildRules(entry =>
            {
                entry.RuleFor(e => e.Key)
                    .Must(supportedLanguages.Contains)
                    .WithMessage(unsupportedLanguageMessage)
                    .OverridePropertyName(string.Empty);

                entry.RuleFor(e => e.Value)
                    .Cascade(CascadeMode.Stop)
                    .NotNull()
                    .WithMessage("Translation is required.")
                    .SetValidator(translationValidator)
                    .OverridePropertyName(string.Empty);
            })
            .OverridePropertyName(string.Empty);
    }
}
