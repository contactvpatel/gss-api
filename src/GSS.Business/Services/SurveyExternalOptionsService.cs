using System.Collections.Immutable;
using Caching.NET;
using Caching.NET.Options;
using GSS.Business.DTOs;
using GSS.Business.Services.Interfaces;
using GSS.Core.Helpers;
using GSS.Core.Models;
using GSS.Util.Models;
using Microsoft.Extensions.Options;

namespace GSS.Business.Services;

/// <summary>
/// Builds the choices of MIS drop downs as the old answer form did (<c>SurveyEntryController.GetQuestionResponses</c>):
/// from the respondent's position, its division (from its first department) and the entities it looks after. MIS
/// calls run one after another; the lists that rarely change come from the cache.
/// </summary>
public class SurveyExternalOptionsService(
    Core.Interfaces.Services.IMisService coreMisService,
    IMisService misService,
    ICacheService cacheService,
    IOptions<SurveyDropDownOptions> options) : ISurveyExternalOptionsService
{
    /// <summary>Question types filled from MIS, as the code table names them.</summary>
    public const string RegionDropDown = "Region Drop Down";

    /// <inheritdoc cref="RegionDropDown"/>
    public const string CenterDropDown = "Center Drop Down";

    /// <inheritdoc cref="RegionDropDown"/>
    public const string ZoneDropDown = "Zone Drop Down";

    /// <inheritdoc cref="RegionDropDown"/>
    public const string KathaSevakDropDown = "KathaSevak Drop Down";

    /// <inheritdoc cref="RegionDropDown"/>
    public const string PujyaSaintDropDown = "Pujya Saint Name Drop Down";

    private static readonly string[] Divisions = ["Division"];
    private static readonly string[] Regions = ["Region"];
    private static readonly string[] Centers = ["Center", "Center/Hari Mandir"];
    private static readonly string[] Zones = ["Zone", "Parasabha"];

    /// <summary>True for the question types whose choices come from MIS.</summary>
    public static bool IsExternal(string questionTypeName)
    {
        return questionTypeName is RegionDropDown or CenterDropDown or ZoneDropDown or KathaSevakDropDown or PujyaSaintDropDown;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<int, IReadOnlyList<SurveyExternalOptionDto>>> GetAsync(
        IReadOnlyList<SurveyQuestionDto> questions, int? positionId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(questions);
        var external = questions.Where(q => IsExternal(q.QuestionTypeName)).ToList();
        Dictionary<int, IReadOnlyList<SurveyExternalOptionDto>> result = [];
        if (external.Count == 0)
        {
            return result;
        }

        var position = positionId is > 0
            ? await GetPositionAsync(positionId.Value, cancellationToken).ConfigureAwait(false)
            : null;
        Dictionary<string, IReadOnlyList<SurveyExternalOptionDto>> byType = new(StringComparer.Ordinal);
        foreach (var question in external)
        {
            if (!byType.TryGetValue(question.QuestionTypeName, out var choices))
            {
                choices = await BuildAsync(question.QuestionTypeName, position, cancellationToken).ConfigureAwait(false);
                byType[question.QuestionTypeName] = choices;
            }

            result[question.QuestionId] = choices;
        }

        return result;
    }

    private async Task<IReadOnlyList<SurveyExternalOptionDto>> BuildAsync(
        string type, MisPositionDetailModel? position, CancellationToken cancellationToken)
    {
        if (type == PujyaSaintDropDown)
        {
            return await GetPujyaSaintsAsync(cancellationToken).ConfigureAwait(false);
        }

        if (position?.AssignedEntities is not { Count: > 0 })
        {
            return [];
        }

        int divisionId = await GetDivisionIdAsync(position, cancellationToken).ConfigureAwait(false);
        if (divisionId == 0)
        {
            return [];
        }

        var entities = type switch
        {
            RegionDropDown => await WalkAsync(position, divisionId, Regions, [Divisions], cancellationToken).ConfigureAwait(false),
            CenterDropDown or KathaSevakDropDown => await WalkAsync(position, divisionId, Centers, [Divisions, Regions], cancellationToken).ConfigureAwait(false),
            ZoneDropDown => await WalkAsync(position, divisionId, Zones, [Divisions, Regions, Centers], cancellationToken).ConfigureAwait(false),
            _ => []
        };

        if (type != KathaSevakDropDown)
        {
            return [.. entities.OrderBy(e => e.Name, StringComparer.CurrentCulture)
                .Select(e => new SurveyExternalOptionDto { Value = e.EntityId, Label = e.Name })];
        }

        return await GetKathaSevaksAsync(position, entities, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// The entities at the target level that the position looks after: those assigned at that level, and the target
    /// level children of those assigned at a level above it.
    /// </summary>
    private async Task<IReadOnlyList<MisEntityDto>> WalkAsync(
        MisPositionDetailModel position,
        int divisionId,
        string[] targetLevelNames,
        string[][] parentLevelNames,
        CancellationToken cancellationToken)
    {
        var geoLevels = await misService.GetGeoLevelsAsync(divisionId, cancellationToken).ConfigureAwait(false);
        int? target = geoLevels.FirstOrDefault(g => targetLevelNames.Contains(g.Name, StringComparer.OrdinalIgnoreCase))?.GeoLevelId;
        if (target is null)
        {
            return [];
        }

        HashSet<int> parentLevels = [.. geoLevels
            .Where(g => parentLevelNames.Any(names => names.Contains(g.Name, StringComparer.OrdinalIgnoreCase)))
            .Select(g => g.GeoLevelId)];
        var divisionEntities = await misService.GetEntitiesAsync(divisionId, cancellationToken).ConfigureAwait(false);
        // MIS can list an entity twice; its first listing counts.
        var levelOf = divisionEntities.DistinctBy(e => e.EntityId).ToDictionary(e => e.EntityId, e => e.GeoLevelId);

        List<MisEntityDto> found = [];
        List<int> parents = [];
        foreach (var assigned in position.AssignedEntities!)
        {
            int level = assigned.GeoLevelId > 0 ? assigned.GeoLevelId : levelOf.GetValueOrDefault(assigned.EntityId);
            if (level == target)
            {
                found.Add(divisionEntities.FirstOrDefault(e => e.EntityId == assigned.EntityId)
                    ?? new MisEntityDto { EntityId = assigned.EntityId, GeoLevelId = level, DivisionId = divisionId, Name = assigned.Name });
            }
            else if (parentLevels.Contains(level))
            {
                parents.Add(assigned.EntityId);
            }
        }

        if (parents.Count > 0)
        {
            found.AddRange(await misService.GetEntityChildrenAsync(divisionId, parents, target.Value, [], cancellationToken).ConfigureAwait(false));
        }

        return [.. found.DistinctBy(e => e.EntityId)];
    }

    private async Task<IReadOnlyList<SurveyExternalOptionDto>> GetKathaSevaksAsync(
        MisPositionDetailModel position, IReadOnlyList<MisEntityDto> centers, CancellationToken cancellationToken)
    {
        int[] departmentIds = [.. (position.Departments ?? []).Select(d => d.DepartmentId).Where(id => id > 0).Distinct()];
        if (departmentIds.Length == 0 || centers.Count == 0)
        {
            return [];
        }

        int? roleId = null;
        foreach (int departmentId in departmentIds)
        {
            var roles = await misService.GetRolesByDepartmentIdAsync(departmentId, cancellationToken).ConfigureAwait(false);
            roleId = roles.FirstOrDefault(r => string.Equals(r.Name, options.Value.KathaSevakRoleName, StringComparison.OrdinalIgnoreCase))?.Id;
            if (roleId is not null)
            {
                break;
            }
        }

        if (roleId is null)
        {
            return [];
        }

        var holders = await coreMisService.GetRolePositionsAsync(
            departmentIds, [.. centers.Select(c => c.EntityId)], roleId.Value, cancellationToken).ConfigureAwait(false);
        return [.. holders
            .Where(p => p.PersonId is > 0)
            .OrderBy(p => p.PersonFirstName, StringComparer.CurrentCulture)
            .ThenBy(p => p.PersonMiddleName, StringComparer.CurrentCulture)
            .ThenBy(p => p.PersonLastName, StringComparer.CurrentCulture)
            .DistinctBy(p => p.PersonId)
            .Select(p => new SurveyExternalOptionDto { Value = p.PersonId!.Value, Label = FullName(p.PersonFirstName, p.PersonMiddleName, p.PersonLastName) })];
    }

    /// <summary>The Pujya Saints, "Last First" by first name, cached for 12 hours.</summary>
    private async Task<IReadOnlyList<SurveyExternalOptionDto>> GetPujyaSaintsAsync(CancellationToken cancellationToken)
    {
        string listCode = options.Value.PujyaSaintListCode;
        int categoryId = options.Value.PujyaSaintCategoryId;
        var saints = await cacheService.GetOrSetAsync(
            CacheKeys.PersonList(listCode, categoryId),
            async cancel =>
            {
                var ids = await coreMisService.GetPersonListIdsAsync(listCode, categoryId, cancel).ConfigureAwait(false);
                var persons = await coreMisService.GetPersonProfilesAsync(ids, cancel).ConfigureAwait(false);
                return persons
                    .OrderBy(p => p.FirstName, StringComparer.CurrentCulture)
                    .Select(p => new SurveyExternalOptionDto
                    {
                        Value = p.PersonId,
                        Label = $"{p.LastName} {p.FirstName}".Trim()
                    })
                    .ToImmutableArray();
            },
            new CacheEntryOverrides
            {
                DistributedExpiration = TimeSpan.FromHours(12),
                LocalExpiration = TimeSpan.FromHours(12),
                FailSafeMaxDuration = TimeSpan.FromHours(24)
            },
            token: cancellationToken).ConfigureAwait(false);
        return saints.IsDefaultOrEmpty ? [] : saints;
    }

    /// <summary>The position, cached 10 minutes (a missing one 1 minute).</summary>
    private async Task<MisPositionDetailModel?> GetPositionAsync(int positionId, CancellationToken cancellationToken)
    {
        return await cacheService.GetOrSetAsync<MisPositionDetailModel?>(
            CacheKeys.PositionDetail(positionId),
            async (ctx, cancel) =>
            {
                var position = await coreMisService.GetPositionDetailAsync(positionId, cancel).ConfigureAwait(false);
                if (position is null)
                {
                    ctx.Overrides.DistributedExpiration = TimeSpan.FromMinutes(1);
                    ctx.Overrides.LocalExpiration = TimeSpan.FromMinutes(1);
                    ctx.Overrides.FailSafeMaxDuration = TimeSpan.FromMinutes(2);
                }

                return position;
            },
            options: new CacheEntryOverrides
            {
                DistributedExpiration = TimeSpan.FromMinutes(10),
                LocalExpiration = TimeSpan.FromMinutes(10),
                FailSafeMaxDuration = TimeSpan.FromMinutes(30)
            },
            token: cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The division of the position's first department, as the old form chose it.</summary>
    private async Task<int> GetDivisionIdAsync(MisPositionDetailModel position, CancellationToken cancellationToken)
    {
        var first = position.Departments?.FirstOrDefault();
        if (first is null)
        {
            return 0;
        }

        if (first.DivisionId > 0)
        {
            return first.DivisionId;
        }

        return (await misService.GetDepartmentByIdAsync(first.DepartmentId, cancellationToken).ConfigureAwait(false))?.DivisionId ?? 0;
    }

    private static string FullName(string? first, string? middle, string? last)
    {
        return string.Join(' ', new[] { first, middle, last }.Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => n!.Trim()));
    }
}
