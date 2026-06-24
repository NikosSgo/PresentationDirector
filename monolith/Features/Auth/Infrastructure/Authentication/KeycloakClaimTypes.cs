namespace LooselyCoupledMonolith.Features.Auth.Infrastructure.Authentication;

public static class KeycloakClaimTypes
{
    public const string Subject = "sub";
    public const string UserId = "user_id";
    public const string Name = "name";
    public const string PreferredUserName = "preferred_username";
    public const string Email = "email";
    public const string RealmAccess = "realm_access";
    public const string ResourceAccess = "resource_access";
    public const string TransformationMarker = "keycloak:claims-transformed";
}
