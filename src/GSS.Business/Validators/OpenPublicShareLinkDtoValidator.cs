using FluentValidation;
using GSS.Business.DTOs;

namespace GSS.Business.Validators;

/// <summary>
/// Validates <see cref="OpenPublicShareLinkDto"/>: a token is required and bounded before it is sent to the provider.
/// </summary>
public class OpenPublicShareLinkDtoValidator : AbstractValidator<OpenPublicShareLinkDto>
{
    /// <summary>The longest CAPTCHA token accepted (Turnstile's are at most 2048 characters).</summary>
    public const int MaxCaptchaTokenLength = 4096;

    /// <summary>Defines the rules.</summary>
    public OpenPublicShareLinkDtoValidator()
    {
        RuleFor(x => x.CaptchaToken)
            .NotEmpty()
            .WithMessage("Complete the CAPTCHA first.")
            .MaximumLength(MaxCaptchaTokenLength)
            .WithMessage($"CaptchaToken must be at most {MaxCaptchaTokenLength} characters.");
    }
}
