using System.Text.Json;
using GSS.Business.DTOs;
using GSS.Business.Helpers;
using GSS.Business.Models;
using GSS.Business.Services.Interfaces;
using GSS.Core.Entities;
using GSS.Core.Interfaces;
using Microsoft.Extensions.Logging;

namespace GSS.Business.Services;

/// <summary>
/// The themes surveys can be designed from: the built-in GSS default, the GSS themes and the departments' own. Only a
/// department's own themes can be written; GSS themes come with migrations. Concurrent edits of one theme are last
/// write wins, like the API's other updates.
/// </summary>
public class SurveyThemeService(
    ISurveyThemeRepository themeRepository,
    ISurveyDesignRepository designRepository,
    IDesignAssetRepository assetRepository,
    ILogger<SurveyThemeService> logger) : ISurveyThemeService
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<SurveyThemeDto>> GetAvailableAsync(
        IReadOnlyList<int> departmentIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(departmentIds);
        var themes = await themeRepository.GetAvailableAsync(departmentIds, cancellationToken).ConfigureAwait(false);
        int[] departmentThemeIds = [.. themes.Where(t => t.DepartmentId is not null).Select(t => t.SurveyThemeId)];
        var used = await designRepository.CountSurveysByThemeAsync(departmentThemeIds, cancellationToken).ConfigureAwait(false);
        return
        [
            SurveyThemes.Default,
            .. themes.Select(t => SurveyThemes.ToDto(t) with
            {
                UsedBySurveys = t.DepartmentId is null ? null : used.GetValueOrDefault(t.SurveyThemeId)
            })
        ];
    }

    /// <inheritdoc />
    public async Task<Result<SurveyThemeDto>> GetAsync(
        int surveyThemeId, IReadOnlyList<int> departmentIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(departmentIds);
        var theme = await themeRepository.GetByIdAsync(surveyThemeId, cancellationToken).ConfigureAwait(false);
        if (theme is null || (theme.DepartmentId is { } departmentId && !departmentIds.Contains(departmentId)))
        {
            return Result<SurveyThemeDto>.NotFound();
        }

        int? used = null;
        if (theme.DepartmentId is not null)
        {
            var counts = await designRepository.CountSurveysByThemeAsync([surveyThemeId], cancellationToken).ConfigureAwait(false);
            used = counts.GetValueOrDefault(surveyThemeId);
        }

        return Result<SurveyThemeDto>.Success(SurveyThemes.ToDto(theme) with { UsedBySurveys = used });
    }

    /// <inheritdoc />
    public async Task<Result<SurveyThemeDto>> CreateAsync(SaveSurveyThemeDto dto, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dto);
        if (dto.DepartmentId is not { } departmentId)
        {
            return Result<SurveyThemeDto>.Failure("Department is required.");
        }

        SurveyTheme theme = new() { DepartmentId = departmentId, Version = 1 };
        if (await ApplyAsync(theme, dto, cancellationToken).ConfigureAwait(false) is { } violation)
        {
            return violation.ToResult<SurveyThemeDto>();
        }

        var added = await themeRepository.AddAsync(theme, cancellationToken).ConfigureAwait(false);
        logger.LogInformation("Survey theme {SurveyThemeId} created", added.SurveyThemeId);
        return Result<SurveyThemeDto>.Success(SurveyThemes.ToDto(added) with { UsedBySurveys = 0 });
    }

    /// <inheritdoc />
    public async Task<Result<int>> UpdateAsync(
        int surveyThemeId, SaveSurveyThemeDto dto, IReadOnlyList<int> departmentIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dto);
        var (theme, rejection) = await FindWritableAsync(surveyThemeId, departmentIds, cancellationToken).ConfigureAwait(false);
        if (theme is null)
        {
            return rejection?.ToResult<int>() ?? Result<int>.NotFound();
        }

        if (dto.DepartmentId is { } departmentId && departmentId != theme.DepartmentId)
        {
            return Result<int>.Failure("A theme can't move to another department.");
        }

        if (await ApplyAsync(theme, dto, cancellationToken).ConfigureAwait(false) is { } violation)
        {
            return violation.ToResult<int>();
        }

        theme.Version++;
        if (!await themeRepository.UpdateAsync(theme, cancellationToken).ConfigureAwait(false))
        {
            return Result<int>.NotFound();
        }

        logger.LogInformation("Survey theme {SurveyThemeId} updated to version {Version}", surveyThemeId, theme.Version);
        return Result<int>.Success(surveyThemeId);
    }

    /// <inheritdoc />
    public async Task<Result<int>> DeleteAsync(
        int surveyThemeId, IReadOnlyList<int> departmentIds, CancellationToken cancellationToken = default)
    {
        var (theme, rejection) = await FindWritableAsync(surveyThemeId, departmentIds, cancellationToken).ConfigureAwait(false);
        if (theme is null)
        {
            return rejection?.ToResult<int>() ?? Result<int>.NotFound();
        }

        var used = await designRepository.CountSurveysByThemeAsync([surveyThemeId], cancellationToken).ConfigureAwait(false);
        if (used.GetValueOrDefault(surveyThemeId) is var surveys and > 0)
        {
            return Result<int>.Conflict(
                $"The theme is used by {surveys} {(surveys == 1 ? "survey" : "surveys")}; give them another theme first.");
        }

        await themeRepository.DeleteAsync(theme, cancellationToken).ConfigureAwait(false);
        logger.LogInformation("Survey theme {SurveyThemeId} deleted", surveyThemeId);
        return Result<int>.Success(surveyThemeId);
    }

    /// <summary>The department theme to write; null, with the reason, when it is missing, out of scope or a GSS theme.</summary>
    private async Task<(SurveyTheme? Theme, RuleViolation? Rejection)> FindWritableAsync(
        int surveyThemeId, IReadOnlyList<int> departmentIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(departmentIds);
        var theme = await themeRepository.GetByIdAsync(surveyThemeId, cancellationToken).ConfigureAwait(false);
        if (theme is null || (theme.DepartmentId is { } departmentId && !departmentIds.Contains(departmentId)))
        {
            return (null, null);
        }

        return theme.DepartmentId is null ? (null, RuleViolation.Conflict("GSS themes can't be changed.")) : (theme, null);
    }

    /// <summary>Copies the DTO onto the theme, after the checks that need the database; null when it is fine.</summary>
    private async Task<RuleViolation?> ApplyAsync(SurveyTheme theme, SaveSurveyThemeDto dto, CancellationToken cancellationToken)
    {
        int departmentId = theme.DepartmentId!.Value;
        string name = dto.Name!.Trim();
        if (await themeRepository.NameExistsAsync(departmentId, name, theme.SurveyThemeId == 0 ? null : theme.SurveyThemeId, cancellationToken)
            .ConfigureAwait(false))
        {
            return RuleViolation.Conflict($"The department already has a theme named '{name}'.");
        }

        Dictionary<string, JsonElement> tokens = new(SurveyThemeTokens.Defaults, StringComparer.Ordinal);
        foreach (var (path, value) in dto.Tokens!)
        {
            tokens[path] = SurveyThemeTokens.Normalize(path, value);
        }

        if (await DesignAssets.FindMissingAsync(assetRepository, tokens, departmentId, cancellationToken).ConfigureAwait(false) is { } missing)
        {
            return RuleViolation.Invalid(missing);
        }

        theme.Name = name;
        theme.TokensJson = SurveyThemeTokens.Serialize(tokens);
        theme.LockedPathsJson = JsonSerializer.Serialize(dto.LockedPaths!.Order(StringComparer.Ordinal).ToArray());
        return null;
    }
}
