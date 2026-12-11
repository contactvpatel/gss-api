using GSS.Business.Helpers;
using GSS.Business.Mappings;
using GSS.Business.Services;
using GSS.Business.Services.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace GSS.Business;

public static class DependencyInjection
{
    public static IServiceCollection AddBusinessServices(this IServiceCollection services)
    {
        // Configure Mapster mappings for optimized performance
        services.AddMapsterConfiguration();

        // Idempotency-Key support for POST creates
        services.AddScoped<IIdempotencyService, IdempotencyService>();

        // Register SSO service (business layer wraps core service)
        services.AddScoped<ISsoV2Service, SsoV2Service>();

        // Register MIS service (business layer wraps core service)
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<IMisService, MisService>();

        // Register ASM service (business layer wraps core service)
        services.AddScoped<IAsmService, AsmService>();

        // Survey Types
        services.AddScoped<ISurveyTypeService, SurveyTypeService>();
        services.AddScoped<ISectionService, SectionService>();
        services.AddScoped<IRegularExpressionService, RegularExpressionService>();

        // Questions
        services.AddScoped<IQuestionService, QuestionService>();
        services.AddScoped<IResponseService, ResponseService>();
        services.AddScoped<IQuestionResponseService, QuestionResponseService>();

        // Survey Sub Types
        services.AddScoped<ISurveySubTypeService, SurveySubTypeService>();

        // Surveys
        services.AddScoped<ISurveyService, SurveyService>();
        services.AddScoped<ISurveyQuestionService, SurveyQuestionService>();
        services.AddScoped<ISurveyFieldRuleService, SurveyFieldRuleService>();
        services.AddScoped<ISurveyLanguageService, SurveyLanguageService>();
        services.AddScoped<ISurveyProgressService, SurveyProgressService>();
        services.AddScoped<ISurveyScheduleService, SurveyScheduleService>();
        services.AddScoped<ISurveyOwnerService, SurveyOwnerService>();
        services.AddScoped<ISurveyCoverageService, SurveyCoverageService>();
        services.AddScoped<ISurveyCloneService, SurveyCloneService>();
        services.AddScoped<ISurveyAssignmentService, SurveyAssignmentService>();
        services.AddScoped<ISurveyThemeService, SurveyThemeService>();
        services.AddScoped<ISurveyDesignService, SurveyDesignService>();
        services.AddScoped<IDesignAssetService, DesignAssetService>();
        services.AddScoped<ISurveyRenderService, SurveyRenderService>();
        services.AddScoped<ISurveyResultsService, SurveyResultsService>();
        services.AddScoped<ISurveyResponsesService, SurveyResponsesService>();
        services.AddScoped<ISurveyResponseExportService, SurveyResponseExportService>();

        // Respondents: the legacy survey entry (old EMS/ERS survey URLs) and host completion callbacks
        services.AddScoped<ISurveyExternalOptionsService, SurveyExternalOptionsService>();
        services.AddScoped<ISurveyCompletionService, SurveyCompletionService>();
        services.AddScoped<ISurveyLaunchService, SurveyLaunchService>();

        // Legacy survey entry (old EMS/ERS survey links): remove with LegacySurveyEntryController to retire it.
        services.AddScoped<ILegacySurveyEntryService, LegacySurveyEntryService>();

        // Share links: the token protector holds the parsed keys, so it is a singleton.
        services.AddSingleton<IShareLinkTokenProtector, ShareLinkTokenProtector>();
        services.AddScoped<ISurveyShareLinkService, SurveyShareLinkService>();
        services.AddScoped<IShareLinkLaunchService, ShareLinkLaunchService>();

        return services;
    }
}
