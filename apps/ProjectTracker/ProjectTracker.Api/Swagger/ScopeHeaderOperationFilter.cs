using GroundUp.Auth.Api.Middleware;
using Microsoft.OpenApi.Models;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace ProjectTracker.Api.Swagger;

/// <summary>
/// Adds the optional <c>X-GroundUp-Scope</c> header (GU-112) to every operation, so "Try it out" can
/// run a request in a scope other than the token's default.
/// </summary>
public sealed class ScopeHeaderOperationFilter : IOperationFilter
{
    /// <inheritdoc />
    public void Apply(OpenApiOperation operation, OperationFilterContext context)
    {
        operation.Parameters ??= new List<OpenApiParameter>();
        operation.Parameters.Add(new OpenApiParameter
        {
            Name = RequestScopeResolutionMiddleware.HeaderName,
            In = ParameterLocation.Header,
            Required = false,
            Description = "The scope to run the request in, as {levelKey}:{scopeId}. Empty uses the token's default.",
            Schema = new OpenApiSchema { Type = "string" }
        });
    }
}