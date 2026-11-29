using GSS.Business.DTOs;
using GSS.Core.Entities;

namespace GSS.Business.Helpers;

/// <summary>Survey themes as the API returns them.</summary>
internal static class SurveyThemes
{
    /// <summary>The built-in GSS default theme.</summary>
    public static readonly SurveyThemeDto Default = new()
    {
        Name = SurveyThemeTokens.DefaultThemeName,
        Version = 1,
        Tokens = SurveyThemeTokens.Defaults
    };

    /// <summary>The theme with every token; the default theme for null.</summary>
    public static SurveyThemeDto ToDto(SurveyTheme? theme)
    {
        return theme is null
            ? Default
            : new SurveyThemeDto
            {
                SurveyThemeId = theme.SurveyThemeId,
                Name = theme.Name,
                DepartmentId = theme.DepartmentId,
                Version = theme.Version,
                Tokens = SurveyThemeTokens.ParseTheme(theme.TokensJson),
                LockedPaths = SurveyThemeTokens.ParseLocks(theme.LockedPathsJson)
            };
    }

    /// <summary>True when a survey of the department may use the theme: a GSS theme or one of the department's.</summary>
    public static bool IsAvailableTo(SurveyTheme theme, int departmentId)
    {
        return theme.DepartmentId is null || theme.DepartmentId == departmentId;
    }
}
