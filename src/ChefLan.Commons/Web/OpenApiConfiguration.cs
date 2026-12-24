using ChefLan.Commons.Auth;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi;

namespace ChefLan.Commons.Web;

/// <summary>A bearer scheme as the API explorer shows it.</summary>
public sealed record OpenApiBearer(string Scheme, string Description)
{
    public static readonly OpenApiBearer Staff =
        new(ChefLanAuthSchemes.Internal, "Staff token from POST /api/v1/admin/auth/login.");

    public static readonly OpenApiBearer Customer =
        new(ChefLanAuthSchemes.Customer, "Customer token from POST /api/v1/auth/login.");
}

public static class OpenApiConfiguration
{
    public static IServiceCollection AddChefLanOpenApi(
        this IServiceCollection services,
        string title,
        string description,
        params OpenApiBearer[] bearers)
    {
        services.AddOpenApi(options =>
            options.AddDocumentTransformer((document, _, _) =>
            {
                document.Info = new OpenApiInfo
                {
                    Title = title,
                    Version = "v1",
                    Description = description,
                };

                document.Components ??= new OpenApiComponents();
                document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();

                foreach (var bearer in bearers)
                {
                    document.Components.SecuritySchemes[bearer.Scheme] = new OpenApiSecurityScheme
                    {
                        Type = SecuritySchemeType.Http,
                        Scheme = "bearer",
                        BearerFormat = "JWT",
                        Description = bearer.Description,
                    };
                }

                return Task.CompletedTask;
            }));

        return services;
    }
}
