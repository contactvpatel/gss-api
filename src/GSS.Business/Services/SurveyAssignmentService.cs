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
/// Assigns a Karyakar Report survey: the coverage rows give the entities, the owner roles give the people, and the
/// schedule gives the report dates. MIS is read first; the write then locks the survey and goes on only if the survey
/// still holds what MIS was read for. Rows are only added, so assigning again is harmless.
/// </summary>
public class SurveyAssignmentService(
    ISurveyRepository surveyRepository,
    ISurveyScheduleRepository scheduleRepository,
    ISurveyOwnerRepository ownerRepository,
    ISurveyEntityRepository entityRepository,
    ISurveyAssignmentRepository assignmentRepository,
    ISurveyAssignmentOwnerRepository assignmentOwnerRepository,
    ISurveyOccurrenceRepository occurrenceRepository,
    IMisService misService,
    IUnitOfWork unitOfWork,
    ILogger<SurveyAssignmentService> logger)
    : ISurveyAssignmentService
{
    private const string FrequencyGroup = "SurveyFrequencyTypeId";
    private const int DaysToReport = 5;

    // One request writes in one transaction under the survey lock, so its size is limited.
    private const int MaxRowsPerRequest = 100_000;

    private const string NotReport = "Only a Karyakar Report survey can be assigned.";
    private const string NotPublished = "Publish the survey before assigning it.";
    private const string NoSchedule = "The survey needs a schedule.";
    private const string UnknownFrequency = "The survey's schedule has an unknown frequency.";
    private const string NoPrimaryOwner = "The survey needs a primary owner.";
    private const string NoCoverage = "The survey needs coverage.";
    private const string NoPeriod = "Pick at least one period.";
    private const string UnusableLevel = "The survey's schedule has a geo level that can't be assigned.";
    private const string Nobody = "Nobody can be assigned: no covered entity has a primary owner position.";

    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<SurveyAssignmentPeriodDto>>> GetPeriodsAsync(
        int surveyId, CancellationToken cancellationToken = default)
    {
        var survey = await surveyRepository.GetByIdAsync(surveyId, cancellationToken).ConfigureAwait(false);
        if (survey is null)
        {
            return Result<IReadOnlyList<SurveyAssignmentPeriodDto>>.NotFound();
        }

        var (setup, violation) = await ReadSetupAsync(survey, cancellationToken).ConfigureAwait(false);
        if (setup is null)
        {
            return violation!.ToResult<IReadOnlyList<SurveyAssignmentPeriodDto>>();
        }

        var assigned = (await occurrenceRepository.GetEndDatesAsync(surveyId, cancellationToken).ConfigureAwait(false))
            .Select(DateOnly.FromDateTime)
            .ToHashSet();

        return Result<IReadOnlyList<SurveyAssignmentPeriodDto>>.Success(
        [
            .. setup.Periods.Select(p => new SurveyAssignmentPeriodDto
            {
                Period = p.Period,
                Dates = p.Dates,
                AssignedDates = [.. p.Dates.Where(assigned.Contains)]
            })
        ]);
    }

    /// <inheritdoc />
    public async Task<Result<SurveyAssignmentSummaryDto>> PreviewAsync(
        int surveyId, SurveyAssignmentRequestDto request, CancellationToken cancellationToken = default)
    {
        var prepared = await PrepareAsync(surveyId, request, cancellationToken).ConfigureAwait(false);
        if (!prepared.IsSuccess)
        {
            return Failed(prepared);
        }

        var target = prepared.Value;
        var changes = await CompareAsync(surveyId, target, cancellationToken).ConfigureAwait(false);
        return Result<SurveyAssignmentSummaryDto>.Success(Summarize(target, changes));
    }

    /// <inheritdoc />
    public async Task<Result<SurveyAssignmentSummaryDto>> AssignAsync(
        int surveyId, SurveyAssignmentRequestDto request, CancellationToken cancellationToken = default)
    {
        var prepared = await PrepareAsync(surveyId, request, cancellationToken).ConfigureAwait(false);
        if (!prepared.IsSuccess)
        {
            return Failed(prepared);
        }

        var target = prepared.Value;
        if (target.Planned.Count == 0)
        {
            return Result<SurveyAssignmentSummaryDto>.Conflict(Nobody);
        }

        return await unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var survey = await surveyRepository.LockAndGetAsync(surveyId, ct).ConfigureAwait(false);
                if (survey is null)
                {
                    return Result<SurveyAssignmentSummaryDto>.NotFound();
                }

                var (setup, violation) = await ReadSetupAsync(survey, ct).ConfigureAwait(false);
                if (setup is null)
                {
                    return violation!.ToResult<SurveyAssignmentSummaryDto>();
                }

                if (setup.Version != target.Setup.Version)
                {
                    return Result<SurveyAssignmentSummaryDto>.Conflict(SurveyReport.Changed);
                }

                var changes = await CompareAsync(surveyId, target, ct).ConfigureAwait(false);
                await WriteAsync(surveyId, setup, changes, ct).ConfigureAwait(false);
                return Result<SurveyAssignmentSummaryDto>.Success(Summarize(target, changes));
            },
            logger,
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The survey's own side of an assignment, or why it cannot be assigned.</summary>
    private async Task<(SurveyAssignmentSetup? Setup, RuleViolation? Violation)> ReadSetupAsync(
        Survey survey, CancellationToken cancellationToken)
    {
        var codes = await surveyRepository.GetCodesAsync(cancellationToken).ConfigureAwait(false);
        if (!SurveyReport.IsKaryakar(survey, codes))
        {
            return (null, RuleViolation.Conflict(NotReport));
        }

        if (!survey.IsActive)
        {
            return (null, RuleViolation.Conflict(NotPublished));
        }

        var schedules = await scheduleRepository.GetBySurveyAsync(survey.Id, cancellationToken).ConfigureAwait(false);
        if (schedules.Count == 0)
        {
            return (null, RuleViolation.Conflict(NoSchedule));
        }

        var schedule = schedules[0];
        string? frequency = codes
            .FirstOrDefault(c => c.GroupName == FrequencyGroup && c.CodeId == schedule.SurveyFrequencyTypeId)
            ?.Name;
        var periods = frequency is null
            ? null
            : SurveyAssignmentCalendar.Periods(
                frequency, DateOnly.FromDateTime(schedule.StartDate), DateOnly.FromDateTime(schedule.EndDate));
        if (periods is null)
        {
            return (null, RuleViolation.Conflict(UnknownFrequency));
        }

        if (SurveyOwnerTypes.Find(codes) is not var (primaryType, secondaryType))
        {
            return (null, RuleViolation.Invalid(SurveyOwnerTypes.Missing));
        }

        var owners = await ownerRepository.GetBySurveyAsync(survey.Id, cancellationToken).ConfigureAwait(false);
        var primary = owners.FirstOrDefault(o => o.SurveyOwnerTypeId == primaryType);
        if (primary is null)
        {
            return (null, RuleViolation.Conflict(NoPrimaryOwner));
        }

        var coverage = await entityRepository.GetBySurveyAsync(survey.Id, cancellationToken).ConfigureAwait(false);
        if (coverage.Count == 0)
        {
            return (null, RuleViolation.Conflict(NoCoverage));
        }

        int[] secondaryRoles = [.. owners.Where(o => o.SurveyOwnerTypeId == secondaryType).Select(o => o.RoleId).Distinct().Order()];
        // Everything MIS is read for and the rows are built from: a difference means starting again.
        string version = string.Join(
            '|',
            survey.DepartmentId,
            schedule.Id,
            schedule.GeoLevelId,
            schedule.StartDate.Ticks,
            schedule.EndDate.Ticks,
            schedule.SurveyFrequencyTypeId,
            primary.RoleId,
            string.Join(',', secondaryRoles),
            string.Join(',', coverage.Select(r => $"{r.GeoLevelId}:{r.EntityTypeId}:{r.EntityId}").Order(StringComparer.Ordinal)));

        return (new SurveyAssignmentSetup(
            survey.DepartmentId, schedule.GeoLevelId, periods, primaryType, secondaryType, primary.RoleId, secondaryRoles,
            coverage, version), null);
    }

    /// <summary>Checks the survey and the periods, then reads from MIS who the survey should be assigned to.</summary>
    private async Task<Result<SurveyAssignmentTarget>> PrepareAsync(
        int surveyId, SurveyAssignmentRequestDto request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var survey = await surveyRepository.GetByIdAsync(surveyId, cancellationToken).ConfigureAwait(false);
        if (survey is null)
        {
            return Result<SurveyAssignmentTarget>.NotFound();
        }

        var (setup, violation) = await ReadSetupAsync(survey, cancellationToken).ConfigureAwait(false);
        if (setup is null)
        {
            return violation!.ToResult<SurveyAssignmentTarget>();
        }

        var offered = setup.Periods.Select(p => p.Period).ToHashSet(StringComparer.Ordinal);
        string[] unknown = [.. request.Periods.Where(p => !offered.Contains(p))];
        if (unknown.Length > 0)
        {
            return Result<SurveyAssignmentTarget>.Failure($"Periods {string.Join(", ", unknown)} can't be assigned.");
        }

        var chosen = request.Periods.ToHashSet(StringComparer.Ordinal);
        DateOnly[] dates = [.. setup.Periods.Where(p => chosen.Contains(p.Period)).SelectMany(p => p.Dates)];
        if (dates.Length == 0)
        {
            return Result<SurveyAssignmentTarget>.Failure(NoPeriod);
        }

        if (await misService.FindDivisionAsync(setup.DepartmentId, cancellationToken).ConfigureAwait(false) is not { } divisionId)
        {
            return Result<SurveyAssignmentTarget>.Failure(SurveyDivision.UnknownDepartment);
        }

        var geoLevels = await misService.GetGeoLevelsAsync(divisionId, cancellationToken).ConfigureAwait(false);
        if (SurveyGeoLevels.ForSchedule(geoLevels, setup.GeoLevelId) is not { } levels)
        {
            return Result<SurveyAssignmentTarget>.Conflict(UnusableLevel);
        }

        var entities = await misService.GetEntitiesAsync(divisionId, cancellationToken).ConfigureAwait(false);
        var plan = SurveyCoveredEntities.Plan(levels, geoLevels, setup.Coverage, entities);
        var covered = plan.EntityIds.ToHashSet();
        var names = entities.GroupBy(e => e.EntityId).ToDictionary(g => g.Key, g => g.First().Name);
        foreach (var query in plan.ChildQueries)
        {
            int[] types = query.EntityTypeId is { } type ? [type] : [];
            var children = await misService
                .GetEntityChildrenAsync(divisionId, query.ParentIds, setup.GeoLevelId, types, cancellationToken)
                .ConfigureAwait(false);
            foreach (var child in children)
            {
                covered.Add(child.EntityId);
                names.TryAdd(child.EntityId, child.Name);
            }
        }

        var positions = await misService
            .GetOwnerPositionsAsync([.. setup.SecondaryRoleIds.Prepend(setup.PrimaryRoleId).Distinct()], cancellationToken)
            .ConfigureAwait(false);
        var planned = SurveyOwnerMatching.Match(covered, setup.PrimaryRoleId, setup.SecondaryRoleIds, positions);
        if (TooLarge(planned, dates.Length) is { } tooLarge)
        {
            return Result<SurveyAssignmentTarget>.Failure(tooLarge);
        }

        return Result<SurveyAssignmentTarget>.Success(new SurveyAssignmentTarget(setup, dates, covered, names, plan.IgnoredRows, planned));
    }

    /// <summary>
    /// Why the assignment is too large for one request, or null. Counted before comparing with the stored rows, so it
    /// is the most the request could write.
    /// </summary>
    private static string? TooLarge(IReadOnlyList<SurveyPlannedAssignment> planned, int dateCount)
    {
        long dates = (long)planned.Count * dateCount;
        if (dates > MaxRowsPerRequest)
        {
            return $"The assignment holds {dates} report dates; the most in one request is {MaxRowsPerRequest}. Pick fewer periods.";
        }

        long owners = planned.Sum(p => (long)p.Secondaries.Count);
        return owners > MaxRowsPerRequest
            ? $"The assignment holds {owners} secondary owners; the most in one request is {MaxRowsPerRequest}. "
                + "Narrow the survey's coverage or secondary owner roles."
            : null;
    }

    private async Task<IReadOnlyList<SurveyAssignmentChange>> CompareAsync(
        int surveyId, SurveyAssignmentTarget target, CancellationToken cancellationToken)
    {
        var assignments = await assignmentRepository.GetBySurveyAsync(surveyId, cancellationToken).ConfigureAwait(false);
        var owners = await assignmentOwnerRepository.GetBySurveyAsync(surveyId, cancellationToken).ConfigureAwait(false);
        var occurrences = await occurrenceRepository
            .GetBySurveyAsync(surveyId, Midnight(target.Dates[0]), Midnight(target.Dates[^1]), cancellationToken)
            .ConfigureAwait(false);
        return SurveyAssignmentPlan.Compare(target.Planned, target.Dates, assignments, owners, occurrences);
    }

    private async Task WriteAsync(
        int surveyId, SurveyAssignmentSetup setup, IReadOnlyList<SurveyAssignmentChange> changes, CancellationToken cancellationToken)
    {
        var added = changes.Where(c => c.SurveyAssignmentId is null).ToDictionary(c => c, c => new SurveyAssignment
        {
            SurveyId = surveyId,
            GeoLevelId = setup.GeoLevelId,
            EntityId = c.Planned.EntityId,
            SurveyOwnerTypeId = setup.PrimaryTypeId,
            PositionId = c.Planned.Primary.PositionId,
            PersonId = c.Planned.Primary.PersonId
        });
        await assignmentRepository.AddInChunksAsync([.. added.Values], cancellationToken).ConfigureAwait(false);

        // The new assignments have their IDs now, which their owners and dates need.
        int IdOf(SurveyAssignmentChange change) => change.SurveyAssignmentId ?? added[change].Id;

        SurveyAssignmentOwner[] owners =
        [
            .. changes.SelectMany(change => change.NewOwners.Select(holder => new SurveyAssignmentOwner
            {
                SurveyAssignmentId = IdOf(change),
                SurveyOwnerTypeId = setup.SecondaryTypeId,
                PositionId = holder.PositionId,
                PersonId = holder.PersonId
            }))
        ];
        await assignmentOwnerRepository.AddInChunksAsync(owners, cancellationToken).ConfigureAwait(false);

        SurveyOccurrence[] occurrences =
        [
            .. changes.SelectMany(change => change.NewDates.Select(date => new SurveyOccurrence
            {
                SurveyAssignmentId = IdOf(change),
                SurveyEndDate = Midnight(date),
                SurveyDueDate = Midnight(DueDate(date))
            }))
        ];
        await occurrenceRepository.AddInChunksAsync(occurrences, cancellationToken).ConfigureAwait(false);

        logger.LogInformation(
            "Survey {SurveyId} assigned: {Assignments} assignments, {Owners} owners, {Occurrences} occurrences added",
            surveyId, added.Count, owners.Length, occurrences.Length);
    }

    private static SurveyAssignmentSummaryDto Summarize(SurveyAssignmentTarget target, IReadOnlyList<SurveyAssignmentChange> changes)
    {
        return SurveyAssignmentPlan.Summarize(target.Dates, target.EntityIds, target.Names, target.IgnoredRows, changes);
    }

    private static Result<SurveyAssignmentSummaryDto> Failed(Result<SurveyAssignmentTarget> result)
    {
        return result.IsNotFound ? Result<SurveyAssignmentSummaryDto>.NotFound()
            : result.IsConflict ? Result<SurveyAssignmentSummaryDto>.Conflict(result.ErrorMessage!)
            : Result<SurveyAssignmentSummaryDto>.Failure(result.ErrorMessage!);
    }

    private static DateTime Midnight(DateOnly date)
    {
        return date.ToDateTime(TimeOnly.MinValue);
    }

    private static DateOnly DueDate(DateOnly end)
    {
        return DateOnly.FromDayNumber(Math.Min(end.DayNumber + DaysToReport, DateOnly.MaxValue.DayNumber));
    }

}
