using FluentValidation;
using GSS.Business.DTOs;
using GSS.Core.Helpers;

namespace GSS.Business.Validators;

/// <summary>
/// Validates <see cref="SaveSurveyOwnersDto"/>.
/// </summary>
public class SaveSurveyOwnersDtoValidator : AbstractValidator<SaveSurveyOwnersDto>
{
    /// <summary>One batch holds every owner, the primary one included.</summary>
    public const int MaxSecondaryOwners = BatchLimits.MaxBatchSize - 1;

    /// <summary>Defines the rules.</summary>
    public SaveSurveyOwnersDtoValidator()
    {
        RuleFor(x => x.PrimaryRoleId)
            .GreaterThan(0)
            .WithMessage("Primary owner is required.");

        RuleFor(x => x.SecondaryRoleIds)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .WithMessage("At least one secondary owner is required.")
            .Must(ids => ids.Count <= MaxSecondaryOwners)
            .WithMessage($"A survey can have at most {MaxSecondaryOwners} secondary owners.")
            .Must(ids => ids.All(id => id > 0))
            .WithMessage("Secondary owners must be valid IDs.")
            .Must(ids => ids.Distinct().Count() == ids.Count)
            .WithMessage("Secondary owners must be distinct.")
            .Must((dto, ids) => !ids.Contains(dto.PrimaryRoleId))
            .WithMessage("The primary owner cannot also be a secondary owner.");
    }
}
