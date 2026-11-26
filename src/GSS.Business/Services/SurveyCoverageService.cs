using GSS.Business.DTOs;
using GSS.Business.Helpers;
using GSS.Business.Models;
using GSS.Business.Services.Interfaces;
using GSS.Core.Entities;
using GSS.Core.Interfaces;
using GSS.Core.Interfaces.Base;
using Microsoft.Extensions.Logging;

namespace GSS.Business.Services;

/// <summary>
/// A Karyakar Report survey's coverage. What a selection can hold depends on the geo level of the survey's schedule.
/// MIS is always read before the transaction. Rows are only added and deleted, never rewritten, so legacy rows are
/// listed as stored.
/// </summary>
public class SurveyCoverageService(
    ISurveyRepository surveyRepository,
    ISurveyScheduleRepository scheduleRepository,
    ISurveyEntityRepository entityRepository,
    IMisService misService,
    IUnitOfWork unitOfWork,
    ILogger<SurveyCoverageService> logger)
    : ISurveyCoverageService
{
    private const string NoSchedule = "The survey needs a schedule with a Region, center or zone geo level.";

    /// <inheritdoc />
    public async Task<Result<SurveyCoverageDto>> GetAsync(int surveyId, CancellationToken cancellationToken = default)
    {
        var survey = await surveyRepository.GetByIdAsync(surveyId, cancellationToken).ConfigureAwait(false);
        if (survey is null)
        {
            return Result<SurveyCoverageDto>.NotFound();
        }

        var schedules = await scheduleRepository.GetBySurveyAsync(surveyId, cancellationToken).ConfigureAwait(false);
        var rows = await entityRepository.GetBySurveyAsync(surveyId, cancellationToken).ConfigureAwait(false);

        return Result<SurveyCoverageDto>.Success(new SurveyCoverageDto
        {
            ScheduleGeoLevelId = schedules.Count == 0 ? null : schedules[0].GeoLevelId,
            Rows = await NameAsync(survey.DepartmentId, rows, cancellationToken).ConfigureAwait(false)
        });
    }

    /// <inheritdoc />
    public async Task<Result<SurveyCoverageOptionsDto>> GetOptionsAsync(
        int surveyId, SurveyCoverageSelectionDto selection, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(selection);

        var survey = await surveyRepository.GetByIdAsync(surveyId, cancellationToken).ConfigureAwait(false);
        if (survey is null)
        {
            return Result<SurveyCoverageOptionsDto>.NotFound();
        }

        var schedules = await scheduleRepository.GetBySurveyAsync(surveyId, cancellationToken).ConfigureAwait(false);
        if (schedules.Count == 0)
        {
            return Result<SurveyCoverageOptionsDto>.Conflict(NoSchedule);
        }

        if (await misService.FindDivisionAsync(survey.DepartmentId, cancellationToken).ConfigureAwait(false) is not { } divisionId)
        {
            return Result<SurveyCoverageOptionsDto>.Failure(SurveyDivision.UnknownDepartment);
        }

        var geoLevels = await misService.GetGeoLevelsAsync(divisionId, cancellationToken).ConfigureAwait(false);
        if (SurveyGeoLevels.ForSchedule(geoLevels, schedules[0].GeoLevelId) is not { } levels)
        {
            return Result<SurveyCoverageOptionsDto>.Conflict(NoSchedule);
        }

        return Result<SurveyCoverageOptionsDto>.Success(
            await OptionsAsync(divisionId, levels, selection, cancellationToken).ConfigureAwait(false));
    }

    /// <inheritdoc />
    public async Task<Result<SurveyCoverageAddedDto>> AddAsync(
        int surveyId, SurveyCoverageSelectionDto selection, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(selection);

        var read = await surveyRepository.GetByIdAsync(surveyId, cancellationToken).ConfigureAwait(false);
        if (read is null)
        {
            return Result<SurveyCoverageAddedDto>.NotFound();
        }

        int departmentId = read.DepartmentId;
        if (await misService.FindDivisionAsync(departmentId, cancellationToken).ConfigureAwait(false) is not { } divisionId)
        {
            return Result<SurveyCoverageAddedDto>.Failure(SurveyDivision.UnknownDepartment);
        }

        var geoLevels = await misService.GetGeoLevelsAsync(divisionId, cancellationToken).ConfigureAwait(false);
        var entities = await misService.GetEntitiesAsync(divisionId, cancellationToken).ConfigureAwait(false);
        var entityTypes = await misService.GetEntityTypesAsync(divisionId, cancellationToken).ConfigureAwait(false);

        return await unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var (survey, _, violation) = await surveyRepository
                    .LockReportAsync(surveyId, departmentId, ct)
                    .ConfigureAwait(false);
                if (survey is null)
                {
                    return violation?.ToResult<SurveyCoverageAddedDto>() ?? Result<SurveyCoverageAddedDto>.NotFound();
                }

                var schedules = await scheduleRepository.GetBySurveyAsync(surveyId, ct).ConfigureAwait(false);
                if (schedules.Count == 0
                    || SurveyGeoLevels.ForSchedule(geoLevels, schedules[0].GeoLevelId) is not { } levels)
                {
                    return Result<SurveyCoverageAddedDto>.Conflict(NoSchedule);
                }

                var (keys, invalid) = SurveyCoverageExpansion.Expand(levels, selection, entities, entityTypes);
                if (invalid is not null)
                {
                    return invalid.ToResult<SurveyCoverageAddedDto>();
                }

                var existing = (await entityRepository.GetBySurveyAsync(surveyId, ct).ConfigureAwait(false))
                    .Select(row => new SurveyCoverageKey(row.GeoLevelId, row.EntityTypeId, row.EntityId))
                    .ToHashSet();
                SurveyEntity[] added =
                [
                    .. keys.Where(key => !existing.Contains(key)).Select(key => new SurveyEntity
                    {
                        SurveyId = surveyId,
                        GeoLevelId = key.GeoLevelId,
                        EntityTypeId = key.EntityTypeId,
                        EntityId = key.EntityId
                    })
                ];

                if (added.Length > 0)
                {
                    await entityRepository.AddRangeAsync(added, ct).ConfigureAwait(false);
                    logger.LogInformation("Survey {SurveyId} coverage rows added: {Count}", surveyId, added.Length);
                }

                return Result<SurveyCoverageAddedDto>.Success(
                    new SurveyCoverageAddedDto { Added = added.Length, Skipped = keys.Count - added.Length });
            },
            logger,
            cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<Result<int>> DeleteAsync(int surveyId, int surveyEntityId, CancellationToken cancellationToken = default)
    {
        return await unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var (survey, _, violation) = await surveyRepository
                    .LockReportAsync(surveyId, departmentId: null, ct)
                    .ConfigureAwait(false);
                if (survey is null)
                {
                    return violation?.ToResult<int>() ?? Result<int>.NotFound();
                }

                var row = await entityRepository.GetByIdAsync(surveyEntityId, ct).ConfigureAwait(false);
                if (row is null)
                {
                    // Deleting a row of this survey again succeeds.
                    return await entityRepository.BelongsToSurveyAsync(surveyEntityId, surveyId, ct).ConfigureAwait(false)
                        ? Result<int>.Success(surveyEntityId)
                        : Result<int>.NotFound();
                }

                if (row.SurveyId != surveyId)
                {
                    return Result<int>.NotFound();
                }

                await entityRepository.DeleteAsync(row, ct).ConfigureAwait(false);
                logger.LogInformation("Survey {SurveyId} coverage row {SurveyEntityId} deleted", surveyId, surveyEntityId);
                return Result<int>.Success(surveyEntityId);
            },
            logger,
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The rows with MIS names, by geo level, entity name and ID. MIS is not called for no rows.</summary>
    private async Task<IReadOnlyList<SurveyCoverageRowDto>> NameAsync(
        int departmentId, IReadOnlyList<SurveyEntity> rows, CancellationToken cancellationToken)
    {
        if (rows.Count == 0)
        {
            return [];
        }

        Dictionary<int, string> levelNames = [];
        Dictionary<int, string> typeNames = [];
        Dictionary<int, string> entityNames = [];
        if (await misService.FindDivisionAsync(departmentId, cancellationToken).ConfigureAwait(false) is { } divisionId)
        {
            var levels = await misService.GetGeoLevelsAsync(divisionId, cancellationToken).ConfigureAwait(false);
            var types = await misService.GetEntityTypesAsync(divisionId, cancellationToken).ConfigureAwait(false);
            var entities = await misService.GetEntitiesAsync(divisionId, cancellationToken).ConfigureAwait(false);
            levelNames = levels.DistinctBy(l => l.GeoLevelId).ToDictionary(l => l.GeoLevelId, l => l.Name);
            typeNames = types.DistinctBy(t => t.EntityTypeId).ToDictionary(t => t.EntityTypeId, t => t.Name);
            entityNames = entities.DistinctBy(e => e.EntityId).ToDictionary(e => e.EntityId, e => e.Name);
        }

        string? Name(Dictionary<int, string> names, int? id) => id is { } key ? names.GetValueOrDefault(key) : null;

        return
        [
            .. rows
                .Select(row => new SurveyCoverageRowDto
                {
                    SurveyEntityId = row.SurveyEntityId,
                    GeoLevelId = row.GeoLevelId,
                    GeoLevelName = Name(levelNames, row.GeoLevelId),
                    EntityTypeId = row.EntityTypeId,
                    EntityTypeName = Name(typeNames, row.EntityTypeId),
                    EntityId = row.EntityId,
                    EntityName = Name(entityNames, row.EntityId)
                })
                .OrderBy(row => row.GeoLevelId)
                .ThenBy(row => row.EntityName, StringComparer.Ordinal)
                .ThenBy(row => row.SurveyEntityId)
        ];
    }

    private async Task<SurveyCoverageOptionsDto> OptionsAsync(
        int divisionId,
        SurveyCoverageLevels levels,
        SurveyCoverageSelectionDto selection,
        CancellationToken cancellationToken)
    {
        var entities = await misService.GetEntitiesAsync(divisionId, cancellationToken).ConfigureAwait(false);
        // A POST accepts only entities of this (cached) list, so children MIS adds meanwhile are not offered either.
        var known = entities.Select(e => e.EntityId).ToHashSet();
        var regions = Picks(entities.Where(e => e.GeoLevelId == levels.RegionGeoLevelId));
        if (levels.Kind == CoverageLevel.Region)
        {
            return new SurveyCoverageOptionsDto { Regions = regions };
        }

        var entityTypes = await misService.GetEntityTypesAsync(divisionId, cancellationToken).ConfigureAwait(false);
        var pickedRegions = selection.RegionIds ?? [];
        var pickedTypes = selection.CenterTypeIds ?? [];

        IReadOnlyList<SurveyPickDto> centers = [];
        if (levels.CenterGeoLevelId is { } centerLevel)
        {
            centers = pickedRegions.Count == 0
                ? Picks(entities.Where(e => e.GeoLevelId == centerLevel
                    && (pickedTypes.Count == 0 || pickedTypes.Contains(e.EntityTypeId))))
                : Picks((await misService
                    .GetEntityChildrenAsync(divisionId, pickedRegions, centerLevel, pickedTypes, cancellationToken)
                    .ConfigureAwait(false)).Where(e => known.Contains(e.EntityId)));
        }

        IReadOnlyList<SurveyPickDto> zones = [];
        if (levels.Kind == CoverageLevel.Zone && levels.ZoneGeoLevelId is { } zoneLevel)
        {
            // Zones lie below the picked centers; picked types narrow them through the centers of those types.
            var parents = selection.CenterIds is { Count: > 0 } pickedCenters ? pickedCenters
                : pickedTypes.Count > 0 ? [.. centers.Select(c => c.Id)]
                : pickedRegions.Count > 0 ? pickedRegions
                : null;
            zones = parents is null
                ? Picks(entities.Where(e => e.GeoLevelId == zoneLevel))
                : Picks((await misService
                    .GetEntityChildrenAsync(divisionId, parents, zoneLevel, [], cancellationToken)
                    .ConfigureAwait(false)).Where(e => known.Contains(e.EntityId)));
        }

        return new SurveyCoverageOptionsDto
        {
            Regions = regions,
            CenterTypes =
            [
                .. entityTypes.Where(t => t.GeoLevelId == levels.CenterGeoLevelId)
                    .Select(t => new SurveyPickDto { Id = t.EntityTypeId, Name = t.Name })
            ],
            Centers = centers,
            Zones = zones
        };
    }

    private static IReadOnlyList<SurveyPickDto> Picks(IEnumerable<MisEntityDto> entities)
    {
        return [.. entities.Select(e => new SurveyPickDto { Id = e.EntityId, Name = e.Name })];
    }
}
