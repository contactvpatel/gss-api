using System.Text.RegularExpressions;
using FluentValidation;
using GSS.Business.DTOs;

namespace GSS.Business.Validators;

/// <summary>
/// Validates <see cref="CreateRegularExpressionDto"/>. Lengths match the <c>dbo.RegularExpression</c> columns.
/// </summary>
public class CreateRegularExpressionDtoValidator : AbstractValidator<CreateRegularExpressionDto>
{
    /// <summary>Longest name (the column's size).</summary>
    public const int NameMaxLength = 100;

    /// <summary>Longest description (the column's size).</summary>
    public const int DescriptionMaxLength = 500;

    /// <summary>Longest pattern (the column's size).</summary>
    public const int PatternMaxLength = 500;

    /// <summary>Longest validation message (the column's size).</summary>
    public const int ValidationMessageMaxLength = 500;

    /// <summary>Longest time a pattern may take to compile and run its probe match.</summary>
    private static readonly TimeSpan PatternTimeout = TimeSpan.FromSeconds(1);

    /// <summary>Defines the rules.</summary>
    public CreateRegularExpressionDtoValidator()
    {
        RuleFor(x => x.Name)
            .NotEmpty()
            .WithMessage("Name is required.")
            .MaximumLength(NameMaxLength)
            .WithMessage($"Name must be at most {NameMaxLength} characters.");

        RuleFor(x => x.Description)
            .MaximumLength(DescriptionMaxLength)
            .WithMessage($"Description must be at most {DescriptionMaxLength} characters.");

        RuleFor(x => x.Pattern)
            .NotEmpty()
            .WithMessage("Pattern is required.")
            .MaximumLength(PatternMaxLength)
            .WithMessage($"Pattern must be at most {PatternMaxLength} characters.")
            .Must(IsValidPattern)
            .WithMessage("Pattern is not a valid regular expression.");

        RuleFor(x => x.ValidationMessage)
            .NotEmpty()
            .WithMessage("Validation message is required.")
            .MaximumLength(ValidationMessageMaxLength)
            .WithMessage($"Validation message must be at most {ValidationMessageMaxLength} characters.");

        RuleFor(x => x.Translations)
            .SetValidator(new RegularExpressionTranslationsValidator()!)
            .When(x => x.Translations != null);
    }

    /// <summary>True if the pattern compiles; an expression that cannot run in time is rejected too.</summary>
    internal static bool IsValidPattern(string? pattern)
    {
        if (string.IsNullOrEmpty(pattern))
        {
            return true;
        }

        try
        {
            _ = Regex.IsMatch(string.Empty, pattern, RegexOptions.None, PatternTimeout);
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
        catch (RegexMatchTimeoutException)
        {
            return false;
        }
    }
}
