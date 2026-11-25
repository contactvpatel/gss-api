using FluentValidation;

namespace GSS.Business.Validators;

/// <summary>
/// The response list of a question: at least one ID, each positive, none repeated, at most <see cref="MaxResponses"/>.
/// </summary>
public class ResponseIdsValidator : AbstractValidator<IReadOnlyList<int>>
{
    /// <summary>Most responses one question can have.</summary>
    public const int MaxResponses = 200;

    /// <summary>Defines the rules.</summary>
    public ResponseIdsValidator()
    {
        RuleFor(x => x)
            .NotEmpty()
            .WithMessage("At least one Response is required.")
            .Must(ids => ids.Count <= MaxResponses)
            .WithMessage($"A Question can have at most {MaxResponses} Responses.")
            .Must(ids => ids.All(id => id > 0))
            .WithMessage("Response IDs must be positive.")
            .Must(ids => ids.Distinct().Count() == ids.Count)
            .WithMessage("A Response can be assigned only once.");
    }
}
