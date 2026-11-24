using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using GSS.Business.Mappings;
using GSS.UnitTests.Common.Models;
using Mapster;

namespace GSS.UnitTests.Common;

/// <summary>Configures the production global Mapster instance plus the domain-neutral test entity mappings.</summary>
internal static class MapsterGlobalSettings
{
    [ModuleInitializer]
    [SuppressMessage("Usage", "CA2255:The 'ModuleInitializer' attribute should not be used in libraries", Justification = "Test assembly global setup.")]
    internal static void Initialize()
    {
        TypeAdapterConfig config = MapsterConfiguration.Configure(TypeAdapterConfig.GlobalSettings);
        config.NewConfig<TestEntity, TestEntityDto>();
        config.NewConfig<CreateTestEntityDto, TestEntity>()
            .Ignore(entity => entity.Id, entity => entity.Created, entity => entity.LastUpdated,
                entity => entity.IsDeleted, entity => entity.CreatedBy, entity => entity.LastUpdatedBy);
        config.NewConfig<UpdateTestEntityDto, TestEntity>()
            .IgnoreNullValues(true)
            .Ignore(entity => entity.Id, entity => entity.Created, entity => entity.LastUpdated,
                entity => entity.IsDeleted, entity => entity.CreatedBy, entity => entity.LastUpdatedBy);
        config.Compile();
    }
}
