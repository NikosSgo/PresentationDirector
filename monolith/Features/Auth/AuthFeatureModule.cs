using LooselyCoupledMonolith.Features.Auth.Infrastructure.Authentication;

namespace LooselyCoupledMonolith.Features.Auth;

public static class AuthFeatureModule
{
    public static IServiceCollection AddAuthFeature(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddKeycloakAuthentication(configuration);
        services.AddApplicationAuthorization();

        return services;
    }
}
