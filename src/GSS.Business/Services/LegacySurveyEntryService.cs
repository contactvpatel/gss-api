using System.Text.Json;
using GSS.Business.DTOs;
using GSS.Business.Helpers;
using GSS.Business.Models;
using GSS.Business.Services.Interfaces;
using GSS.Core.Models;
using GSS.Util.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GSS.Business.Services;

/// <summary>
/// The legacy survey entry: opens a survey from an old EMS/ERS survey link (decrypting an ERS one), resolving who
/// answers as the old MVC page did, and fixes that context in a launch. Answering goes through
/// <see cref="ISurveyLaunchService"/> with access to the entry's own launches only. Everything legacy-only lives here,
/// in <see cref="LegacySurveyQuery"/> and in <see cref="LegacySurveyEntryOptions"/>, so retiring the entry deletes them
/// and leaves the launch service as it is.
/// </summary>
public partial class LegacySurveyEntryService(
    ISurveyRenderService renderService,
    ISurveyLaunchService launchService,
    Core.Interfaces.Services.IMisService coreMisService,
    IOptions<LegacySurveyEntryOptions> entryOptions,
    TimeProvider timeProvider,
    ILogger<LegacySurveyEntryService> logger) : ILegacySurveyEntryService
{
    private const string TextBox = "Text Box";

    /// <summary>The entry's endpoints use only launches it opened: anyone holding the launch ID, no sign-in.</summary>
    private static readonly SurveyLaunchAccess Access = new(SurveyLaunchSources.LegacyUrl);

    /// <inheritdoc />
    public async Task<Result<SurveyLaunchFormDto>> OpenAsync(CreateLegacySurveyLaunchDto dto, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dto);
        var options = entryOptions.Value;
        if (!options.Enabled)
        {
            return Result<SurveyLaunchFormDto>.NotFound();
        }

        LegacySurveyContext? context;
        if (dto.Format == "encrypted")
        {
            if (string.IsNullOrWhiteSpace(options.SecretKey))
            {
                return Result<SurveyLaunchFormDto>.Failure("Encrypted survey links are not accepted here.");
            }

            context = LegacySurveyQuery.ParseEncrypted(dto.Query, options.SecretKey);
            if (context is null)
            {
                LogUnreadableLink(dto.SurveyId);
                return Result<SurveyLaunchFormDto>.Failure("The survey link could not be read.");
            }
        }
        else
        {
            context = LegacySurveyQuery.ParsePlain(dto.Query);
        }

        Guid applicationId = options.DefaultApplicationId;
        if (context.ApplicationId is { } aid && !Guid.TryParse(aid, out applicationId))
        {
            return Result<SurveyLaunchFormDto>.Failure("The survey link names an unknown application.");
        }

        var render = await renderService.GetAsync(dto.SurveyId, cancellationToken).ConfigureAwait(false);
        if (!render.IsSuccess)
        {
            return Result<SurveyLaunchFormDto>.NotFound();
        }

        // Who answers, as the old page decided: a position's holder, else uid; a position's role, else rid.
        int userId = context.UserId;
        int? roleId = context.RoleId;
        if (context.PositionId is > 0)
        {
            var position = await coreMisService.GetPositionDetailAsync(context.PositionId.Value, cancellationToken).ConfigureAwait(false);
            if (position is not null)
            {
                roleId = position.RoleId;
                userId = position.PersonId ?? context.UserId;
            }
        }

        if (context.EventId is null && context.SurveyOccurrenceId is null)
        {
            // Q2 dropped: the old page showed any response of the survey here; now nothing is loaded and a save adds one.
            LogLookupWithoutEvent(dto.SurveyId, applicationId);
        }

        DateTime now = timeProvider.GetUtcNow().UtcDateTime;
        var launch = new SurveyLaunchRecord
        {
            LaunchKey = Guid.NewGuid(),
            Source = SurveyLaunchSources.LegacyUrl,
            SurveyId = dto.SurveyId,
            ApplicationId = applicationId,
            UserId = userId,
            RoleId = roleId,
            PositionId = context.PositionId,
            EventId = context.EventId,
            EntityId = context.EntityId,
            GeoLevelId = context.GeoLevelId,
            DepartmentId = context.DepartmentId,
            SurveyOccurrenceId = context.SurveyOccurrenceId,
            PersonId = context.PersonId,
            PersonEntityId = context.PersonEntityId,
            Mode = context.IsViewOnly ? SurveyLaunchModes.View : SurveyLaunchModes.Respond,
            HostTheme = context.Theme is { } theme ? theme[..Math.Min(theme.Length, 50)].ToLowerInvariant() : null,
            PrefillJson = Prefill(dto.SurveyId, context.FamilyInfo, render.Value.Questions),
            Created = now,
            ExpiresAt = now + options.LaunchLifetime
        };

        var form = await launchService.CreateAsync(launch, render.Value, cancellationToken).ConfigureAwait(false);

        // Logged per application, so the logs show which hosts still open surveys this way before the entry is retired.
        LogOpened(dto.SurveyId, applicationId, launch.LaunchKey, dto.Format, launch.Mode);
        return form;
    }

    /// <inheritdoc />
    public Task<Result<SurveyLaunchFormDto>> GetFormAsync(Guid launchId, CancellationToken cancellationToken = default)
    {
        return entryOptions.Value.Enabled
            ? launchService.GetFormAsync(Access, launchId, cancellationToken)
            : Task.FromResult(Result<SurveyLaunchFormDto>.NotFound());
    }

    /// <inheritdoc />
    public Task<Result<SurveyLaunchSavedDto>> SaveResponseAsync(
        Guid launchId, SaveSurveyLaunchResponseDto dto, CancellationToken cancellationToken = default)
    {
        return entryOptions.Value.Enabled
            ? launchService.SaveResponseAsync(Access, launchId, dto, cancellationToken)
            : Task.FromResult(Result<SurveyLaunchSavedDto>.NotFound());
    }

    /// <inheritdoc />
    public Task<Result<DesignAssetFileDto>> GetAssetAsync(Guid launchId, int designAssetId, CancellationToken cancellationToken = default)
    {
        return entryOptions.Value.Enabled
            ? launchService.GetAssetAsync(Access, launchId, designAssetId, cancellationToken)
            : Task.FromResult(Result<DesignAssetFileDto>.NotFound());
    }

    /// <summary>
    /// Text box answers from the link's <c>familyinfo</c>, by question ID, for the surveys configured for it: a key
    /// matches a question whose name equals it with underscores read as spaces, ignoring case.
    /// </summary>
    private string? Prefill(int surveyId, string? familyInfo, IReadOnlyList<SurveyQuestionDto> questions)
    {
        if (string.IsNullOrWhiteSpace(familyInfo) || !entryOptions.Value.FamilyInfoSurveyIds.Contains(surveyId))
        {
            return null;
        }

        var values = LegacySurveyQuery.ReadFamilyInfo(familyInfo);

        if (values is null)
        {
            LogUnreadablePrefill(surveyId);
            return null;
        }

        Dictionary<int, string> prefill = [];
        foreach (var question in questions.Where(q => q.QuestionTypeName == TextBox))
        {
            foreach ((string key, string? value) in values)
            {
                if (!string.IsNullOrWhiteSpace(value)
                    && string.Equals(question.Name.Trim(), key.Replace('_', ' ').Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    prefill[question.QuestionId] = value;
                }
            }
        }

        return prefill.Count == 0 ? null : JsonSerializer.Serialize(prefill);
    }

    [LoggerMessage(EventId = 3210, Level = LogLevel.Information,
        Message = "Survey {SurveyId} opened from a legacy link for application {ApplicationId} as launch {LaunchId} ({Format}, {Mode})")]
    private partial void LogOpened(int surveyId, Guid applicationId, Guid launchId, string format, string mode);

    [LoggerMessage(EventId = 3211, Level = LogLevel.Warning, Message = "A legacy link to survey {SurveyId} could not be decrypted")]
    private partial void LogUnreadableLink(int surveyId);

    [LoggerMessage(EventId = 3212, Level = LogLevel.Information,
        Message = "Survey {SurveyId} opened for application {ApplicationId} without an event or occurrence: no saved response is loaded, and a save adds a new one")]
    private partial void LogLookupWithoutEvent(int surveyId, Guid applicationId);

    [LoggerMessage(EventId = 3216, Level = LogLevel.Warning, Message = "The familyinfo of a link to survey {SurveyId} is not a JSON object; nothing is prefilled")]
    private partial void LogUnreadablePrefill(int surveyId);
}
