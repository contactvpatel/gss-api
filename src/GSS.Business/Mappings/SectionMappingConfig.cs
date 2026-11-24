using GSS.Business.DTOs;
using GSS.Core.Entities;
using Mapster;

namespace GSS.Business.Mappings;

/// <summary>
/// Mapster maps for <see cref="Section"/>. The identity property is server-owned, like the base members.
/// </summary>
public class SectionMappingConfig : IRegister
{
    /// <inheritdoc />
    public void Register(TypeAdapterConfig config)
    {
        config.NewConfig<Section, SectionDto>();

        config.NewConfig<CreateSectionDto, Section>()
            .IgnoreEntityManagedMembers()
            .Ignore(e => e.SectionId);

        config.NewConfig<UpdateSectionDto, Section>()
            .IgnoreNullValues(true)
            .IgnoreEntityManagedMembers()
            .Ignore(e => e.SectionId);
    }
}
