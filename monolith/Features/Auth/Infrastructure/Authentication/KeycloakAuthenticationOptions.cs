namespace LooselyCoupledMonolith.Features.Auth.Infrastructure.Authentication;

public sealed class KeycloakAuthenticationOptions
{
    public const string SectionName = "Authentication";

    public string Authority { get; set; } = string.Empty;
    public bool RequireHttpsMetadata { get; set; } = true;
    public string[] ValidIssuers { get; set; } = [];
    public string[] ValidAudiences { get; set; } = [];
}
