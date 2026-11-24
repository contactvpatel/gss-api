using GSS.Business.DTOs;
using GSS.Core.Entities;
using Mapster;

namespace GSS.Business.Mappings;

/// <summary>
/// Mapster maps for <see cref="RegularExpression"/>. The identity property is server-owned, like the base members.
/// </summary>
public class RegularExpressionMappingConfig : IRegister
{
    /// <inheritdoc />
    public void Register(TypeAdapterConfig config)
    {
        config.NewConfig<RegularExpression, RegularExpressionDto>();

        config.NewConfig<CreateRegularExpressionDto, RegularExpression>()
            .IgnoreEntityManagedMembers()
            .Ignore(e => e.RegularExpressionId);

        config.NewConfig<UpdateRegularExpressionDto, RegularExpression>()
            .IgnoreNullValues(true)
            .IgnoreEntityManagedMembers()
            .Ignore(e => e.RegularExpressionId);
    }
}
