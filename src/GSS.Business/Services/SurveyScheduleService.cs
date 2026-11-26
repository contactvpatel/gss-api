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
/// A Karyakar Report survey's schedule. A survey has one: the lowest ID where the legacy data holds more, and a save
/// removes the others. The geo level and frequency are checked only when new or changed, so old schedules stay
/// editable.
/// </summary>
public class SurveyScheduleService(
    ISurveyRepository surveyRepository,
    ISurveyScheduleRepository scheduleRepository,
    ISurveyEntityRepository entityRepository,
    IMisService misService,
    IUnitOfWork unitOfWork,
    ILogger<SurveyScheduleService> logger)
    : ISurveyScheduleService
{
    private const string FrequencyGroup = "SurveyFrequencyTypeId";

    /// <inheritdoc />
    public async Task<Result<SurveyScheduleStepDto>> GetAsync(int surveyId, CancellationToken cancellationToken = default)
    {
        var survey = await surveyRepository.GetByIdAsync(surveyId, cancellationToken).ConfigureAwait(false);
        if (survey is null)
        {
            return Result<SurveyScheduleStepDto>.NotFound();
        }

        var schedules = await scheduleRepository.GetBySurveyAsync(surveyId, cancellationToken).ConfigureAwait(false);
        var levels = await misService.GetDivisionGeoLevelsAsync(survey.DepartmentId, cancellationToken).ConfigureAwait(false);

        return Result<SurveyScheduleStepDto>.Success(new SurveyScheduleStepDto
        {
            Schedule = schedules.Count == 0 ? null : ToDto(schedules[0]),
            GeoLevels = SurveyGeoLevels.Selectable(levels ?? [])
        });
    }

    /// <inheritdoc />
    public async Task<Result<int>> SaveAsync(
        int surveyId, SaveSurveyScheduleDto dto, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dto);

        var read = await surveyRepository.GetByIdAsync(surveyId, cancellationToken).ConfigureAwait(false);
        if (read is null)
        {
            return Result<int>.NotFound();
        }

        int departmentId = read.DepartmentId;
        var levels = await misService.GetDivisionGeoLevelsAsync(departmentId, cancellationToken).ConfigureAwait(false);
        if (levels is null)
        {
            return Result<int>.Failure(SurveyDivision.UnknownDepartment);
        }

        return await unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var (survey, codes, violation) = await surveyRepository
                    .LockReportAsync(surveyId, departmentId, ct)
                    .ConfigureAwait(false);
                if (survey is null)
                {
                    return violation?.ToResult<int>() ?? Result<int>.NotFound();
                }

                var schedules = await scheduleRepository.GetBySurveyAsync(surveyId, ct).ConfigureAwait(false);
                var current = schedules.Count == 0 ? null : schedules[0];

                if (current?.SurveyFrequencyTypeId != dto.SurveyFrequencyTypeId
                    && !codes.Any(c => c.GroupName == FrequencyGroup && c.CodeId == dto.SurveyFrequencyTypeId))
                {
                    return Result<int>.Failure($"Frequency {dto.SurveyFrequencyTypeId} does not exist.");
                }

                if (current?.GeoLevelId != dto.GeoLevelId)
                {
                    if (!SurveyGeoLevels.Selectable(levels).Any(l => l.GeoLevelId == dto.GeoLevelId))
                    {
                        return Result<int>.Failure($"Geo level {dto.GeoLevelId} cannot be used for a schedule.");
                    }

                    // Coverage rows are built for the level, so under another one they would mean something else.
                    if (current is not null
                        && (await entityRepository.GetBySurveyAsync(surveyId, ct).ConfigureAwait(false)).Count > 0)
                    {
                        return Result<int>.Conflict("Remove the survey's coverage before changing the geo level.");
                    }
                }

                return await WriteAsync(surveyId, dto, schedules, ct).ConfigureAwait(false);
            },
            logger,
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Writes the first of the survey's schedules (or adds one) and removes the rest.</summary>
    private async Task<Result<int>> WriteAsync(
        int surveyId, SaveSurveyScheduleDto dto, IReadOnlyList<SurveySchedule> schedules, CancellationToken cancellationToken)
    {
        var current = schedules.Count == 0 ? null : schedules[0];
        SurveySchedule[] extras = [.. schedules.Skip(1)];
        bool changed = current is null || ToDto(current) != ToDto(current.SurveyScheduleId, dto);
        if (!changed && extras.Length == 0)
        {
            return Result<int>.Success(surveyId);
        }

        if (extras.Length > 0)
        {
            await scheduleRepository.DeleteRangeAsync(extras, cancellationToken).ConfigureAwait(false);
        }

        if (changed)
        {
            var schedule = current ?? new SurveySchedule { SurveyId = surveyId };
            schedule.GeoLevelId = dto.GeoLevelId;
            schedule.StartDate = dto.StartDate.ToDateTime(TimeOnly.MinValue);
            schedule.EndDate = dto.EndDate.ToDateTime(TimeOnly.MinValue);
            schedule.SurveyFrequencyTypeId = dto.SurveyFrequencyTypeId;
            schedule.AllowOnDemandSurveyCreation = dto.AllowOnDemandSurveyCreation;

            if (current is null)
            {
                await scheduleRepository.AddAsync(schedule, cancellationToken).ConfigureAwait(false);
            }
            else if (!await scheduleRepository.UpdateAsync(schedule, cancellationToken).ConfigureAwait(false))
            {
                return Result<int>.NotFound();
            }
        }

        logger.LogInformation("Survey {SurveyId} schedule saved", surveyId);
        return Result<int>.Success(surveyId);
    }

    private static SurveyScheduleDto ToDto(SurveySchedule schedule)
    {
        return new SurveyScheduleDto
        {
            SurveyScheduleId = schedule.SurveyScheduleId,
            GeoLevelId = schedule.GeoLevelId,
            StartDate = DateOnly.FromDateTime(schedule.StartDate),
            EndDate = DateOnly.FromDateTime(schedule.EndDate),
            SurveyFrequencyTypeId = schedule.SurveyFrequencyTypeId,
            AllowOnDemandSurveyCreation = schedule.AllowOnDemandSurveyCreation
        };
    }

    private static SurveyScheduleDto ToDto(int surveyScheduleId, SaveSurveyScheduleDto dto)
    {
        return new SurveyScheduleDto
        {
            SurveyScheduleId = surveyScheduleId,
            GeoLevelId = dto.GeoLevelId,
            StartDate = dto.StartDate,
            EndDate = dto.EndDate,
            SurveyFrequencyTypeId = dto.SurveyFrequencyTypeId,
            AllowOnDemandSurveyCreation = dto.AllowOnDemandSurveyCreation
        };
    }
}
