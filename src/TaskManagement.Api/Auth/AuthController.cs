using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TaskManagement.Application.Auth;
using TaskManagement.Domain.Users;

namespace TaskManagement.Api.Auth;

[ApiController]
[Route("api/auth")]
public sealed class AuthController(AuthService auth) : ControllerBase
{
    private const string RefreshCookie = "__Secure-task_refresh";

    [HttpPost("register")]
    public async Task<ActionResult<UserResponse>> Register(RegisterRequest request, CancellationToken cancellationToken)
    {
        var user = await auth.RegisterAsync(request.FullName, request.Email, request.Password, cancellationToken);
        return StatusCode(StatusCodes.Status201Created, UserResponse.From(user));
    }

    [HttpPost("login")]
    [TypeFilter(typeof(TrustedOriginFilter))]
    public async Task<IssuedAccessToken> Login(LoginRequest request, CancellationToken cancellationToken) =>
        SetSession(await auth.LoginAsync(request.Email, request.Password, cancellationToken));

    [HttpPost("refresh")]
    [TypeFilter(typeof(TrustedOriginFilter))]
    public async Task<IssuedAccessToken> Refresh(CancellationToken cancellationToken) =>
        SetSession(await auth.RefreshAsync(Request.Cookies[RefreshCookie], cancellationToken));

    [HttpPost("logout")]
    [TypeFilter(typeof(TrustedOriginFilter))]
    public async Task<IActionResult> Logout(CancellationToken cancellationToken)
    {
        await auth.LogoutAsync(Request.Cookies[RefreshCookie], cancellationToken);
        Response.Cookies.Delete(RefreshCookie, CreateCookieOptions());
        return NoContent();
    }

    [Authorize]
    [HttpGet("me")]
    public async Task<UserResponse> Me(CancellationToken cancellationToken)
    {
        var userId = AuthenticatedUser.GetId(User) ?? throw new AuthenticationFailedException();
        return UserResponse.From(await auth.GetUserAsync(userId, cancellationToken));
    }

    private IssuedAccessToken SetSession(AuthSession session)
    {
        var options = CreateCookieOptions();
        options.Expires = session.RefreshExpiresAtUtc;
        Response.Cookies.Append(RefreshCookie, session.RefreshSecret, options);
        Response.Headers.CacheControl = "no-store";
        return session.Access;
    }

    private static CookieOptions CreateCookieOptions() => new()
    {
        HttpOnly = true,
        Secure = true,
        SameSite = SameSiteMode.Strict,
        Path = "/api/auth"
    };

    public sealed record RegisterRequest(string FullName, string Email, string Password);
    public sealed record LoginRequest([Required] string Email, [Required] string Password);
    public sealed record UserResponse(Guid Id, string FullName, string Email, DateTimeOffset CreatedAtUtc)
    {
        internal static UserResponse From(User user) => new(user.Id, user.FullName, user.Email, user.CreatedAtUtc);
    }
}
