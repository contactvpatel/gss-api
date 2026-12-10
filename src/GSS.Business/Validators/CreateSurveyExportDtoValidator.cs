using FluentValidation;
using GSS.Business.DTOs;
using GSS.Core.Models;

namespace GSS.Business.Validators;

/// <summary>Validates <see cref="CreateSurveyExportDto"/>: a format of xlsx or csv.</summary>
public class CreateSurveyExportDtoValidator : AbstractValidator<CreateSurveyExportDto>
{
    /// <summary>The message for a missing or unknown format.</summary>
    public const string FormatMessage = "Format must be xlsx or csv.";

    /// <summary>Defines the rules.</summary>
    public CreateSurveyExportDtoValidator()
    {
        RuleFor(x => x.Format).Must(IsFormat).WithMessage(FormatMessage);
    }

    /// <summary>True for xlsx or csv, exactly.</summary>
    public static bool IsFormat(string? format)
    {
        return ExportFormats.IsKnown(format);
    }
}
