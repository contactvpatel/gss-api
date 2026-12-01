using System.Text.Json.Serialization;
using GSS.Core.Models;

namespace GSS.Infrastructure.Helpers;

/// <summary>
/// Source-generated JSON context for external service models.
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    PropertyNameCaseInsensitive = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    WriteIndented = false)]
[JsonSerializable(typeof(SsoAuthResponse))]
[JsonSerializable(typeof(DepartmentModel))]
[JsonSerializable(typeof(RoleTypeModel))]
[JsonSerializable(typeof(RoleModel))]
[JsonSerializable(typeof(PositionModel))]
[JsonSerializable(typeof(PersonPositionModel))]
[JsonSerializable(typeof(AsmResponseModel))]
[JsonSerializable(typeof(ApplicationAccessModel))]
[JsonSerializable(typeof(ExternalApiResponse<AsmResponseModel>))]
[JsonSerializable(typeof(DepartmentAccessModel))]
[JsonSerializable(typeof(GrantedDepartmentModel))]
[JsonSerializable(typeof(ExternalApiResponse<DepartmentAccessModel>))]
[JsonSerializable(typeof(ApiErrorModel))]
[JsonSerializable(typeof(RenewTokenRequest))]
[JsonSerializable(typeof(ExternalApiResponse<DepartmentModel>))]
[JsonSerializable(typeof(ExternalApiResponse<RoleTypeModel>))]
[JsonSerializable(typeof(ExternalApiResponse<RoleModel>))]
[JsonSerializable(typeof(ExternalApiResponse<PositionModel>))]
[JsonSerializable(typeof(ExternalApiResponse<PersonPositionModel>))]
[JsonSerializable(typeof(ExternalApiResponse<MisGeoLevelModel>))]
[JsonSerializable(typeof(ExternalApiResponse<MisEntityTypeModel>))]
[JsonSerializable(typeof(ExternalApiResponse<MisEntityModel>))]
[JsonSerializable(typeof(ExternalApiResponse<MisOwnerPositionModel>))]
[JsonSerializable(typeof(ExternalApiResponse<MisPositionDetailModel>))]
[JsonSerializable(typeof(ExternalApiResponse<MisPersonModel>))]
[JsonSerializable(typeof(ExternalApiResponse<int>))]
public partial class JsonContext : JsonSerializerContext
{
}
