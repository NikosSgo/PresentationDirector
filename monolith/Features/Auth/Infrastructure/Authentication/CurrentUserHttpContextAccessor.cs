using System.Security.Claims;
using LooselyCoupledMonolith.Features.Auth.Application.Services;

namespace LooselyCoupledMonolith.Features.Auth.Infrastructure.Authentication;

public sealed class CurrentUserHttpContextAccessor(
    IHttpContextAccessor httpContextAccessor
) : ICurrentUser
{
    public bool IsAuthenticated => Principal?.Identity?.IsAuthenticated ?? false;

    public Guid? UserId
    {
        get
        {
            var userIdValue =
                FindFirstValue(KeycloakClaimTypes.UserId) ??
                SubjectId;

            return Guid.TryParse(userIdValue, out var userId) ? userId : null;
        }
    }

    public string? SubjectId =>
        FindFirstValue(ClaimTypes.NameIdentifier) ??
        FindFirstValue(KeycloakClaimTypes.Subject) ??
        FindFirstValue(KeycloakClaimTypes.UserId);

    public string? UserName =>
        FindFirstValue(ClaimTypes.Name) ??
        FindFirstValue(KeycloakClaimTypes.PreferredUserName);

    public string? Email =>
        FindFirstValue(ClaimTypes.Email) ??
        FindFirstValue(KeycloakClaimTypes.Email);

    public IReadOnlyCollection<string> Roles =>
        Principal?
            .FindAll(ClaimTypes.Role)
            .Select(claim => claim.Value)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray() ?? Array.Empty<string>();

    public bool IsInRole(string role) =>
        Roles.Contains(role, StringComparer.OrdinalIgnoreCase);

    public string? FindFirstValue(string claimType) =>
        Principal?.FindFirst(claimType)?.Value;

    private ClaimsPrincipal? Principal => httpContextAccessor.HttpContext?.User;
}
