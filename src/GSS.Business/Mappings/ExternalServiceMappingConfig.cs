using GSS.Business.DTOs;
using GSS.Core.Models;
using Mapster;

namespace GSS.Business.Mappings;

/// <summary>
/// Mapster maps for SSO, MIS and ASM models (Core) to their Business DTOs.
/// </summary>
public class ExternalServiceMappingConfig : IRegister
{
    public void Register(TypeAdapterConfig config)
    {
        config.NewConfig<Core.Models.SsoAuthResponse, DTOs.SsoAuthResponse>();
        config.NewConfig<DepartmentModel, DepartmentDto>();
        config.NewConfig<RoleTypeModel, RoleTypeDto>();
        config.NewConfig<RoleModel, RoleDto>();
        config.NewConfig<PositionModel, PositionDto>();
        config.NewConfig<PersonPositionModel, PersonPositionDto>();
        // System.Text.Json lets MIS's "geoLevel": null through. Levels are matched by name, so a nameless one is never
        // selectable.
        config.NewConfig<MisGeoLevelModel, MisGeoLevelDto>()
            .Map(dest => dest.Name, src => src.Name ?? string.Empty);
        config.NewConfig<MisEntityTypeModel, MisEntityTypeDto>();
        config.NewConfig<MisEntityModel, MisEntityDto>();
        // MIS may send no list, a null entry or a blank name; the DTO holds only names that can be matched.
        config.NewConfig<MisOwnerPositionModel, MisOwnerPositionDto>()
            .Map(dest => dest.HierarchyNames, src => (src.AssignedEntities ?? new List<MisAssignedEntityModel>())
                .Where(e => e != null && !string.IsNullOrWhiteSpace(e.HierarchyName))
                .Select(e => e.HierarchyName!)
                .ToList());
        // System.Text.Json ignores nullable annotations, so ASM's "applicationAccess": null (or a null entry) reaches the
        // model; the cached DTO always holds a list of entries, or the permission check would throw (500) until exp.
        config.NewConfig<AsmResponseModel, AsmResponseDto>()
            .Map(dest => dest.ApplicationAccess, src => (src.ApplicationAccess ?? new List<ApplicationAccessModel>()).Where(a => a != null).ToList());
        config.NewConfig<ApplicationAccessModel, ApplicationAccessDto>();
        // Same null tolerance as above: a null list or entry from ASM becomes an empty list or is dropped.
        config.NewConfig<DepartmentAccessModel, DepartmentAccessDto>()
            .Map(dest => dest.DepartmentAccess, src => (src.DepartmentAccess ?? new List<GrantedDepartmentModel>()).Where(d => d != null).ToList());
        config.NewConfig<GrantedDepartmentModel, GrantedDepartmentDto>();
    }
}
