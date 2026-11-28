using GSS.Business.DTOs;
using GSS.Business.Helpers;
using GSS.Business.Models;
using GSS.Business.Services.Base;
using GSS.Business.Services.Interfaces;
using GSS.Core.Entities;
using GSS.Core.Interfaces;
using Microsoft.Extensions.Logging;

namespace GSS.Business.Services;

/// <summary>
/// Regular expression business rules: a name is unique among the active regular expressions, and one that survey
/// templates use can't be deleted.
/// </summary>
public class RegularExpressionService(
    IRegularExpressionRepository regularExpressionRepository,
    ILogger<RegularExpressionService> logger)
    : EntityServiceBase<RegularExpression, RegularExpressionDto, CreateRegularExpressionDto, UpdateRegularExpressionDto>(regularExpressionRepository, logger),
        IRegularExpressionService
{
    /// <inheritdoc />
    protected override string EntityName => "RegularExpression";

    /// <inheritdoc />
    protected override Task<RuleViolation?> ValidateCreateAsync(IReadOnlyList<CreateRegularExpressionDto> createDtos, CancellationToken cancellationToken)
    {
        return ValidateAsync([.. createDtos.Select(d => (d.Name, ExcludeId: 0))], cancellationToken);
    }

    /// <inheritdoc />
    protected override Task<RuleViolation?> ValidateUpdateAsync(
        IReadOnlyList<(RegularExpression Current, UpdateRegularExpressionDto UpdateDto)> updates,
        CancellationToken cancellationToken)
    {
        // A null field keeps the current value, so the rules run on the values the row will have.
        return ValidateAsync([.. updates.Select(u => (u.UpdateDto.Name ?? u.Current.Name, ExcludeId: u.Current.Id))], cancellationToken);
    }

    /// <summary>A regular expression used by active survey templates can't be deleted (409). One query.</summary>
    protected override async Task<RuleViolation?> ValidateDeleteAsync(IReadOnlyList<RegularExpression> entities, CancellationToken cancellationToken)
    {
        var used = await regularExpressionRepository.FindIdsInUseAsync([.. entities.Select(e => e.Id)], cancellationToken).ConfigureAwait(false);
        return RuleViolation.ConflictIfAny(used, "Regular Expressions used by active Survey Templates can't be deleted.");
    }

    /// <inheritdoc />
    public async Task<UsingSurveysDto> GetSurveysAsync(
        int regularExpressionId, IReadOnlyList<int> departmentIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(departmentIds);

        var usages = await regularExpressionRepository.GetSurveyUsagesAsync([regularExpressionId], cancellationToken).ConfigureAwait(false);
        return SurveyUsages.ForCaller(usages, departmentIds);
    }

    /// <summary>No name repeats in the request or matches another active regular expression (one query per distinct name).</summary>
    private async Task<RuleViolation?> ValidateAsync(IReadOnlyList<(string Name, int ExcludeId)> rows, CancellationToken cancellationToken)
    {
        var seen = new HashSet<string>();
        foreach (var (name, excludeId) in rows)
        {
            if (!seen.Add(name.ToUpperInvariant()))
            {
                return RuleViolation.Conflict($"Regular Expression '{name}' appears more than once.");
            }

            if (await regularExpressionRepository.NameExistsAsync(name, excludeId, cancellationToken).ConfigureAwait(false))
            {
                return RuleViolation.Conflict($"Regular Expression '{name}' already exists.");
            }
        }

        return null;
    }
}
