namespace LooselyCoupledMonolith.Features.Auth.Application.Services;

public interface ICurrentUser
{
    bool IsAuthenticated { get; }
    Guid? UserId { get; }
    string? SubjectId { get; }
    string? UserName { get; }
    string? Email { get; }
    IReadOnlyCollection<string> Roles { get; }

    bool IsInRole(string role);
    string? FindFirstValue(string claimType);
}
