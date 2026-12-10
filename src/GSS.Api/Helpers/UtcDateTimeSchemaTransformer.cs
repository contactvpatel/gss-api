using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace GSS.Api.Helpers;

/// <summary>
/// Types <see cref="DateTime"/> values as strings in the OpenAPI document. The JSON options carry the UTC converter, and
/// the document generator leaves a type with a custom converter untyped, keeping only <c>format: date-time</c>.
/// </summary>
public sealed class UtcDateTimeSchemaTransformer : IOpenApiSchemaTransformer
{
    /// <inheritdoc />
    public Task TransformAsync(OpenApiSchema schema, OpenApiSchemaTransformerContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentNullException.ThrowIfNull(context);

        Type type = context.JsonTypeInfo.Type;
        if (schema.Type is null && (type == typeof(DateTime) || type == typeof(DateTime?)))
        {
            schema.Type = type == typeof(DateTime?) ? JsonSchemaType.String | JsonSchemaType.Null : JsonSchemaType.String;
            schema.Format ??= "date-time";
        }

        return Task.CompletedTask;
    }
}
