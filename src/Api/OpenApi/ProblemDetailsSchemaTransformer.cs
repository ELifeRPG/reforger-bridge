using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace ELifeRPG.Bridge.Api.OpenApi;

/// <summary>
/// Declares the extension members the Bridge passes on from the Central API (see
/// ApiCallExtensions.ToProblem), so the mod's generated ProblemDetails struct gets fields for them.
/// All are optional: absent on problems the Central API doesn't mark, and an absent
/// <c>retryable</c> means false.
/// </summary>
public sealed class ProblemDetailsSchemaTransformer : IOpenApiSchemaTransformer
{
    public Task TransformAsync(OpenApiSchema schema, OpenApiSchemaTransformerContext context, CancellationToken cancellationToken)
    {
        if (context.JsonTypeInfo.Type != typeof(Microsoft.AspNetCore.Mvc.ProblemDetails))
        {
            return Task.CompletedTask;
        }

        schema.Properties ??= new Dictionary<string, IOpenApiSchema>();
        schema.Properties["code"] = new OpenApiSchema
        {
            Type = JsonSchemaType.String | JsonSchemaType.Null,
            Description = "Machine-readable reason, e.g. insufficient_balance or concurrent_modification.",
        };
        schema.Properties["retryable"] = new OpenApiSchema
        {
            Type = JsonSchemaType.Boolean | JsonSchemaType.Null,
            Description = "Whether resending the same request can succeed. Absent means false.",
        };
        schema.Properties["retryAfter"] = new OpenApiSchema
        {
            Type = JsonSchemaType.Integer | JsonSchemaType.Null,
            Format = "int32",
            Description = "Seconds to wait before trying again, when the Central API said (e.g. a 429 from the phone lock screen). Mirrors the Retry-After header.",
        };

        return Task.CompletedTask;
    }
}
