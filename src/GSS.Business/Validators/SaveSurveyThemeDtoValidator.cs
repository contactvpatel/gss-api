using FluentValidation;
using GSS.Business.DTOs;
using GSS.Business.Helpers;

namespace GSS.Business.Validators;

/// <summary>
/// Validates <see cref="SaveSurveyThemeDto"/>: a name, every setting known with a value the renderer understands, and
/// locks on known settings only. The department's scope and its images are checked by the controller and service.
/// </summary>
public class SaveSurveyThemeDtoValidator : AbstractValidator<SaveSurveyThemeDto>
{
    /// <summary>The longest theme name.</summary>
    public const int MaxNameLength = 100;

    /// <summary>Defines the rules.</summary>
    public SaveSurveyThemeDtoValidator()
    {
        RuleFor(x => x.DepartmentId)
            .GreaterThan(0)
            .WithMessage("Department must be a valid ID.")
            .When(x => x.DepartmentId is not null);

        RuleFor(x => x.Name)
            .Must(name => !string.IsNullOrWhiteSpace(name))
            .WithMessage("Name is required.")
            .MaximumLength(MaxNameLength)
            .WithMessage($"Name must be at most {MaxNameLength} characters.");

        RuleFor(x => x.Tokens)
            .NotNull()
            .WithMessage("Tokens is required.");

        RuleFor(x => x.Tokens!)
            .Custom((tokens, context) =>
            {
                foreach (var (path, value) in tokens)
                {
                    if (SurveyThemeTokens.Check(path, value) is { } error)
                    {
                        context.AddFailure($"Tokens.{path}", error);
                    }
                }
            })
            .When(x => x.Tokens is not null);

        RuleFor(x => x.LockedPaths)
            .NotNull()
            .WithMessage("Locked settings is required; send an empty list for none.");

        RuleFor(x => x.LockedPaths!)
            .Custom((paths, context) =>
            {
                foreach (string? path in paths)
                {
                    if (path is null || !SurveyThemeTokens.Rules.ContainsKey(path))
                    {
                        context.AddFailure("LockedPaths", $"'{path}' is not a design setting.");
                    }
                }

                if (paths.Distinct(StringComparer.Ordinal).Count() != paths.Count)
                {
                    context.AddFailure("LockedPaths", "Each setting can be locked once.");
                }
            })
            .When(x => x.LockedPaths is not null);
    }
}
