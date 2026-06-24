using Microsoft.AspNetCore.Authentication.JwtBearer;

namespace LooselyCoupledMonolith.Features.Auth.Infrastructure.Authentication;

public static class ApplicationAuthenticationSchemes
{
    public static readonly string Token = JwtBearerDefaults.AuthenticationScheme;
}
