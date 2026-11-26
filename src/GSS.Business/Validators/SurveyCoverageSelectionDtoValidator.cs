using System.Linq.Expressions;
using FluentValidation;
using GSS.Business.DTOs;
using GSS.Core.Helpers;

namespace GSS.Business.Validators;

/// <summary>
/// Validates <see cref="SurveyCoverageSelectionDto"/>, in a request body or a query string. Whether the picked IDs
/// exist is checked against MIS by the service.
/// </summary>
public class SurveyCoverageSelectionDtoValidator : AbstractValidator<SurveyCoverageSelectionDto>
{
    /// <summary>Defines the rules.</summary>
    public SurveyCoverageSelectionDtoValidator()
    {
        RuleForList(x => x.RegionIds, "Regions");
        RuleForList(x => x.CenterTypeIds, "Center types");
        RuleForList(x => x.CenterIds, "Centers");
        RuleForList(x => x.ZoneIds, "Zones");
    }

    private void RuleForList(Expression<Func<SurveyCoverageSelectionDto, IReadOnlyList<int>?>> list, string name)
    {
        RuleFor(list)
            .Cascade(CascadeMode.Stop)
            .Must(ids => ids is null || ids.Count <= BatchLimits.MaxBatchSize)
            .WithMessage($"{name} can hold at most {BatchLimits.MaxBatchSize} IDs.")
            .Must(ids => ids is null || ids.All(id => id > 0))
            .WithMessage($"{name} must be valid IDs.")
            .Must(ids => ids is null || ids.Distinct().Count() == ids.Count)
            .WithMessage($"{name} must be distinct.");
    }
}
