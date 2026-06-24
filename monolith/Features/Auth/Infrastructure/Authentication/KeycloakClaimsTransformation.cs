using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;

namespace LooselyCoupledMonolith.Features.Auth.Infrastructure.Authentication;

public sealed class KeycloakClaimsTransformation : IClaimsTransformation
{
    public Task<ClaimsPrincipal> TransformAsync(ClaimsPrincipal principal)
    {
        if (principal.Identity?.IsAuthenticated != true ||
            principal.HasClaim(KeycloakClaimTypes.TransformationMarker, "true"))
        {
            return Task.FromResult(principal);
        }

        var identity = principal.Identities.FirstOrDefault(static item => item.IsAuthenticated);
        if (identity is null)
        {
            return Task.FromResult(principal);
        }

        AddClaimIfMissing(identity, ClaimTypes.NameIdentifier,
            principal.FindFirst(KeycloakClaimTypes.UserId)?.Value ??
            principal.FindFirst(KeycloakClaimTypes.Subject)?.Value);
        AddClaimIfMissing(identity, ClaimTypes.Name,
            principal.FindFirst(KeycloakClaimTypes.PreferredUserName)?.Value ??
            principal.FindFirst(KeycloakClaimTypes.Name)?.Value);
        AddClaimIfMissing(identity, ClaimTypes.Email,
            principal.FindFirst(KeycloakClaimTypes.Email)?.Value);

        foreach (var role in ExtractRoles(principal))
        {
            if (!principal.HasClaim(ClaimTypes.Role, role))
            {
                identity.AddClaim(new Claim(ClaimTypes.Role, role));
            }
        }

        identity.AddClaim(new Claim(KeycloakClaimTypes.TransformationMarker, "true"));

        return Task.FromResult(principal);
    }

    private static void AddClaimIfMissing(ClaimsIdentity identity, string claimType, string? claimValue)
    {
        if (string.IsNullOrWhiteSpace(claimValue) || identity.HasClaim(claimType, claimValue))
        {
            return;
        }

        identity.AddClaim(new Claim(claimType, claimValue));
    }

    private static IEnumerable<string> ExtractRoles(ClaimsPrincipal principal) =>
        ExtractRealmRoles(principal)
            .Concat(ExtractResourceRoles(principal))
            .Distinct(StringComparer.OrdinalIgnoreCase);

    private static IReadOnlyCollection<string> ExtractRealmRoles(ClaimsPrincipal principal)
    {
        var claimValue = principal.FindFirst(KeycloakClaimTypes.RealmAccess)?.Value;
        if (string.IsNullOrWhiteSpace(claimValue))
        {
            return Array.Empty<string>();
        }

        try
        {
            using var document = JsonDocument.Parse(claimValue);
            if (!document.RootElement.TryGetProperty("roles", out var rolesElement) ||
                rolesElement.ValueKind != JsonValueKind.Array)
            {
                return Array.Empty<string>();
            }

            return rolesElement
                .EnumerateArray()
                .Select(static element => element.GetString())
                .Where(static role => !string.IsNullOrWhiteSpace(role))
                .Cast<string>()
                .ToArray();
        }
        catch (JsonException)
        {
            return Array.Empty<string>();
        }
    }

    private static IReadOnlyCollection<string> ExtractResourceRoles(ClaimsPrincipal principal)
    {
        var claimValue = principal.FindFirst(KeycloakClaimTypes.ResourceAccess)?.Value;
        if (string.IsNullOrWhiteSpace(claimValue))
        {
            return Array.Empty<string>();
        }

        try
        {
            using var document = JsonDocument.Parse(claimValue);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return Array.Empty<string>();
            }

            return document.RootElement
                .EnumerateObject()
                .Where(static clientAccess =>
                    clientAccess.Value.TryGetProperty("roles", out var rolesElement) &&
                    rolesElement.ValueKind == JsonValueKind.Array)
                .SelectMany(static clientAccess => clientAccess.Value.GetProperty("roles").EnumerateArray())
                .Select(static element => element.GetString())
                .Where(static role => !string.IsNullOrWhiteSpace(role))
                .Cast<string>()
                .ToArray();
        }
        catch (JsonException)
        {
            return Array.Empty<string>();
        }
    }
}
