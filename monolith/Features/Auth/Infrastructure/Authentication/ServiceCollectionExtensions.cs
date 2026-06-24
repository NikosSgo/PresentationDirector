using System.Security.Claims;
using LooselyCoupledMonolith.Features.Auth.Application.Authorization;
using LooselyCoupledMonolith.Features.Auth.Application.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;

namespace LooselyCoupledMonolith.Features.Auth.Infrastructure.Authentication;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddKeycloakAuthentication(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services
            .AddOptions<KeycloakAuthenticationOptions>()
            .Bind(configuration.GetSection(KeycloakAuthenticationOptions.SectionName));

        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentUser, CurrentUserHttpContextAccessor>();
        services.AddTransient<IClaimsTransformation, KeycloakClaimsTransformation>();

        var authOptions = configuration
                              .GetSection(KeycloakAuthenticationOptions.SectionName)
                              .Get<KeycloakAuthenticationOptions>() ??
                          new KeycloakAuthenticationOptions();
        var authority = authOptions.Authority.TrimEnd('/');
        if (string.IsNullOrWhiteSpace(authority))
        {
            throw new InvalidOperationException("Authentication authority is not configured.");
        }

        services
            .AddAuthentication(options =>
            {
                options.DefaultScheme = ApplicationAuthenticationSchemes.Token;
                options.DefaultAuthenticateScheme = ApplicationAuthenticationSchemes.Token;
                options.DefaultChallengeScheme = ApplicationAuthenticationSchemes.Token;
                options.DefaultForbidScheme = ApplicationAuthenticationSchemes.Token;
            })
            .AddJwtBearer(ApplicationAuthenticationSchemes.Token, options =>
            {
                options.Authority = authority;
                options.MetadataAddress = $"{authority}/.well-known/openid-configuration";
                options.RequireHttpsMetadata = authOptions.RequireHttpsMetadata;
                options.MapInboundClaims = false;

                options.TokenValidationParameters = CreateTokenValidationParameters(
                    authOptions,
                    authority);
                options.Events = new JwtBearerEvents
                {
                    OnMessageReceived = context =>
                    {
                        if (!string.IsNullOrWhiteSpace(context.Token))
                        {
                            return Task.CompletedTask;
                        }

                        if (!context.HttpContext.Request.Path.StartsWithSegments("/hubs", StringComparison.OrdinalIgnoreCase))
                        {
                            return Task.CompletedTask;
                        }

                        var accessToken = context.Request.Query["access_token"].ToString();
                        if (!string.IsNullOrWhiteSpace(accessToken))
                        {
                            context.Token = accessToken;
                        }

                        return Task.CompletedTask;
                    }
                };
            });

        return services;
    }

    public static IServiceCollection AddApplicationAuthorization(this IServiceCollection services)
    {
        services.AddAuthorizationBuilder()
            .AddPolicy(ApplicationAuthorizationPolicies.TokenUser, policy =>
            {
                policy.RequireAuthenticatedUser();
                policy.AddAuthenticationSchemes(ApplicationAuthenticationSchemes.Token);
            });

        return services;
    }

    private static TokenValidationParameters CreateTokenValidationParameters(
        KeycloakAuthenticationOptions authOptions,
        string? authority = null)
    {
        var parameters = new TokenValidationParameters
        {
            NameClaimType = KeycloakClaimTypes.PreferredUserName,
            RoleClaimType = ClaimTypes.Role
        };

        if (authOptions.ValidIssuers is { Length: > 0 })
        {
            parameters.ValidIssuers = authOptions.ValidIssuers;
        }
        else if (!string.IsNullOrWhiteSpace(authority))
        {
            parameters.ValidIssuers = [authority];
        }

        if (authOptions.ValidAudiences is not { Length: > 0 })
        {
            parameters.ValidateAudience = false;
            return parameters;
        }

        parameters.ValidAudiences = authOptions.ValidAudiences;
        return parameters;
    }
}
