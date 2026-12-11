using GSS.Core.Interfaces;
using GSS.Core.Interfaces.Base;
using GSS.Infrastructure.Helpers;
using GSS.Infrastructure.Interfaces;
using GSS.Infrastructure.Repositories;
using GSS.Util;
using GSS.Util.Models;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace GSS.Infrastructure.Extensions;

/// <summary>
/// Extension methods for registering data access infrastructure (Dapper, repositories, unit of work).
/// </summary>
public static class DataAccessExtensions
{
    /// <summary>
    /// Registers the validated <c>DbConnectionSettings</c>, Dapper connection factory, transaction manager and unit of work.
    /// </summary>
    public static IServiceCollection AddInfrastructureDataAccess(this IServiceCollection services, IConfiguration configuration)
    {
        // One section; invalid or missing settings fail startup and name the key.
        services.AddOptions<DbConnectionModel>()
            .Bind(configuration.GetSection(ConfigurationKeys.DbConnectionSettings))
            .ValidateOnStart();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<DbConnectionModel>, DbConnectionModelValidator>());

        // Clock for repository audit timestamps; Business registers the same instance.
        services.TryAddSingleton(TimeProvider.System);

        // Register Dapper connection factory (for Dapper repositories)
        services.AddSingleton<IDapperConnectionFactory, DapperConnectionFactory>();

        // A separate small pool for the database health checks (readiness must not depend on request-pool capacity)
        services.AddSingleton<IHealthCheckConnectionFactory, HealthCheckConnectionFactory>();

        // Process-wide Dapper settings (datetime2, server-side IN lists) before any query runs
        DapperSettings.EnsureConfigured();

        // SqlClient pool counters republished on the GSS.Database meter (list it in OpenTelemetryOptions:Meters)
        DatabaseMetrics.EnsureStarted();

        // SqlException numbers to provider-neutral failure kinds, for the Api's exception handler
        services.AddSingleton<IDatabaseErrorClassifier, SqlServerErrorClassifier>();

        // Register Dapper transaction manager (scoped for request-based transactions)
        services.AddScoped<IDapperTransactionManager, DapperTransactionManager>();

        // Register unit of work for batch operations (shares transaction manager with repositories)
        services.AddScoped<IUnitOfWork, UnitOfWork>();

        // Stored responses of requests sent with an Idempotency-Key
        services.AddScoped<IIdempotencyRepository, IdempotencyRepository>();
        services.AddScoped<ISurveyTypeRepository, SurveyTypeRepository>();
        services.AddScoped<ISectionRepository, SectionRepository>();
        services.AddScoped<IRegularExpressionRepository, RegularExpressionRepository>();
        services.AddScoped<ISurveySubTypeRepository, SurveySubTypeRepository>();
        services.AddScoped<IQuestionRepository, QuestionRepository>();
        services.AddScoped<IResponseRepository, ResponseRepository>();
        services.AddScoped<IQuestionResponseRepository, QuestionResponseRepository>();
        services.AddScoped<ISurveyRepository, SurveyRepository>();
        services.AddScoped<ISurveyTemplateRepository, SurveyTemplateRepository>();
        services.AddScoped<ISurveyTemplateRegularExpressionRepository, SurveyTemplateRegularExpressionRepository>();
        services.AddScoped<ISurveyFieldRuleRepository, SurveyFieldRuleRepository>();
        services.AddScoped<ISurveyFieldRuleConditionRepository, SurveyFieldRuleConditionRepository>();
        services.AddScoped<ISurveyFieldRuleActionRepository, SurveyFieldRuleActionRepository>();
        services.AddScoped<ISurveyFieldRuleBranchRepository, SurveyFieldRuleBranchRepository>();
        services.AddScoped<ISurveyFieldRuleEffectRepository, SurveyFieldRuleEffectRepository>();
        services.AddScoped<ISurveyScheduleRepository, SurveyScheduleRepository>();
        services.AddScoped<ISurveyOwnerRepository, SurveyOwnerRepository>();
        services.AddScoped<ISurveyEntityRepository, SurveyEntityRepository>();
        services.AddScoped<ISurveyAssignmentRepository, SurveyAssignmentRepository>();
        services.AddScoped<ISurveyAssignmentOwnerRepository, SurveyAssignmentOwnerRepository>();
        services.AddScoped<ISurveyOccurrenceRepository, SurveyOccurrenceRepository>();
        services.AddScoped<ISurveyThemeRepository, SurveyThemeRepository>();
        services.AddScoped<ISurveyDesignRepository, SurveyDesignRepository>();
        services.AddScoped<ISurveyDesignVersionRepository, SurveyDesignVersionRepository>();
        services.AddScoped<IDesignAssetRepository, DesignAssetRepository>();
        services.AddScoped<ISurveyShareLinkRepository, SurveyShareLinkRepository>();
        services.AddScoped<ISurveyLaunchRepository, SurveyLaunchRepository>();
        services.AddScoped<ISurveyResponseRepository, SurveyResponseRepository>();
        services.AddScoped<ISurveyResultsRepository, SurveyResultsRepository>();
        services.AddScoped<ISurveyResponseBrowseRepository, SurveyResponseBrowseRepository>();
        services.AddScoped<ISurveyResponseExportRepository, SurveyResponseExportRepository>();
        services.AddScoped<ISurveyCompletionOutboxRepository, SurveyCompletionOutboxRepository>();

        return services;
    }
}
