using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using TaskManagement.Application.Auth;

namespace TaskManagement.Api.Auth;

internal static class AuthRegistration
{
    public static void AddTaskManagementAuth(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<AuthJwtOptions>()
            .Bind(configuration.GetSection("Jwt"))
            .Validate(options => !string.IsNullOrWhiteSpace(options.Issuer) && !string.IsNullOrWhiteSpace(options.Audience) &&
                                 options.AccessTokenLifetimeMinutes is > 0 and <= 60 &&
                                 options.RefreshTokenLifetimeDays is > 0 and <= 90,
                "Configure a JWT issuer, audience, access lifetime of 1–60 minutes, and refresh lifetime of 1–90 days.");
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IPasswordService, AspNetPasswordService>();
        services.AddSingleton<IAccessTokenIssuer, JwtAccessTokenIssuer>();
        services.AddSingleton(provider => new AuthSessionOptions(TimeSpan.FromDays(
            provider.GetRequiredService<IOptions<AuthJwtOptions>>().Value.RefreshTokenLifetimeDays)));
        services.AddScoped<AuthService>();

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        services.AddAuthorization();
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<AuthJwtOptions>, TimeProvider>((bearer, configured, clock) =>
            {
                var settings = configured.Value;
                bearer.MapInboundClaims = false;
                bearer.IncludeErrorDetails = false;
                bearer.TokenValidationParameters = new TokenValidationParameters
                {
                    RequireSignedTokens = true,
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = settings.CreateSigningKey(),
                    ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                    ValidateIssuer = true,
                    ValidIssuer = settings.Issuer,
                    ValidateAudience = true,
                    ValidAudience = settings.Audience,
                    IgnoreTrailingSlashWhenValidatingAudience = false,
                    RequireExpirationTime = true,
                    ValidateLifetime = true,
                    ClockSkew = TimeSpan.Zero,
                    LifetimeValidator = (notBefore, expires, _, _) =>
                    {
                        var now = clock.GetUtcNow().UtcDateTime;
                        return expires is { } deadline && now < deadline && (notBefore is null || notBefore <= now);
                    }
                };
                bearer.Events = new JwtBearerEvents
                {
                    OnTokenValidated = context =>
                    {
                        if (AuthenticatedUser.GetId(context.Principal) is null)
                        {
                            context.Fail("The subject is not a valid user ID.");
                        }

                        return Task.CompletedTask;
                    }
                };
            });
    }
}
