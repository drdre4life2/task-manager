using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Microsoft.Net.Http.Headers;
using TaskManagement.Api.Auth;
using TaskManagement.Application.Auth;
using TaskManagement.Infrastructure.Persistence;
using Xunit;

namespace TaskManagement.IntegrationTests.Auth;

public sealed class AuthHttpTests(SqlServerFixture fixture) : IClassFixture<SqlServerFixture>
{
    private const string Password = "a long test password";
    private const string CookieName = "__Secure-task_refresh";
    private const string TrustedOrigin = "https://localhost:3000";
    private const string UntrustedOrigin = "https://untrusted.example";

    [Fact]
    public async Task Registration_persists_a_normalized_user_and_returns_only_safe_fields()
    {
        using var client = fixture.CreateClient();
        var email = NewEmail();
        using var response = await Register(client, $"  {email.ToUpperInvariant()}  ", " Test User ");

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(4, json.EnumerateObject().Count());
        Assert.Equal(email, json.GetProperty("email").GetString());
        Assert.Equal("Test User", json.GetProperty("fullName").GetString());

        await using var scope = fixture.Services.CreateAsyncScope();
        var user = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>()
            .Users.SingleAsync(user => user.Email == email);
        Assert.Equal(user.Id, json.GetProperty("id").GetGuid());
        Assert.NotEqual(Password, user.PasswordHash);
        Assert.True(scope.ServiceProvider.GetRequiredService<IPasswordService>().Verify(user.PasswordHash, Password));
        Assert.DoesNotContain(user.PasswordHash, json.GetRawText());
    }

    [Theory]
    [InlineData("email")]
    [InlineData("blank name")]
    [InlineData("long name")]
    [InlineData("password")]
    public async Task Registration_rejects_invalid_fields(string invalidField)
    {
        using var client = fixture.CreateClient();
        var email = invalidField == "email" ? "invalid-address" : NewEmail();
        var name = invalidField switch { "blank name" => "  ", "long name" => new string('x', 151), _ => "Test User" };
        var password = invalidField == "password" ? "short" : Password;
        using var response = await Register(client, email, name, password);

        var problem = await AssertProblem(response, HttpStatusCode.BadRequest);
        var field = invalidField.EndsWith("name", StringComparison.Ordinal) ? "fullName" : invalidField;
        Assert.NotEmpty(problem.GetProperty("errors").GetProperty(field).EnumerateArray());
    }

    [Fact]
    public async Task Duplicate_registration_normalizes_email_and_uses_the_unique_index_under_concurrency()
    {
        using var client = fixture.CreateClient();
        var email = NewEmail();
        var responses = await Task.WhenAll(Register(client, email), Register(client, $"  {email.ToUpperInvariant()}  "));
        using var created = Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Created);
        using var conflict = Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Conflict);
        var concurrentProblem = await AssertProblem(conflict, HttpStatusCode.Conflict);
        using var retry = await Register(client, $" {email} ");
        var retryProblem = await AssertProblem(retry, HttpStatusCode.Conflict);
        Assert.Equal(retryProblem.GetProperty("detail").GetString(), concurrentProblem.GetProperty("detail").GetString());

        await using var scope = fixture.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Equal(1, await context.Users.CountAsync(user => user.Email == email));
    }

    [Fact]
    public async Task Incorrect_password_and_unknown_email_have_the_same_public_response()
    {
        using var client = fixture.CreateClient();
        var email = await CreateUser(client);
        using var incorrect = await Login(client, email, "wrong password");
        using var unknown = await Login(client, NewEmail());
        var incorrectProblem = await AssertProblem(incorrect, HttpStatusCode.Unauthorized);
        var unknownProblem = await AssertProblem(unknown, HttpStatusCode.Unauthorized);
        Assert.Equal(incorrectProblem.GetProperty("detail").GetString(), unknownProblem.GetProperty("detail").GetString());
        AssertBearerChallenge(incorrect);
        AssertBearerChallenge(unknown);
        Assert.False(incorrect.Headers.Contains("Set-Cookie"));
        Assert.False(unknown.Headers.Contains("Set-Cookie"));
    }

    [Theory]
    [InlineData("absent")]
    [InlineData("malformed")]
    [InlineData("subject")]
    [InlineData("signature")]
    [InlineData("issuer")]
    [InlineData("audience")]
    [InlineData("expired")]
    public async Task Invalid_bearer_identity_is_challenged_before_reaching_the_protected_endpoint(string issue)
    {
        using var client = fixture.CreateClient();
        var bearer = issue switch { "absent" => null, "malformed" => "not-a-jwt", _ => CreateInvalidJwt(issue) };
        using var response = await Send(client, HttpMethod.Get, "/api/auth/me", bearer: bearer);
        await AssertProblem(response, HttpStatusCode.Unauthorized);
        AssertBearerChallenge(response);
    }

    [Fact]
    public async Task An_authenticated_user_without_a_required_role_receives_a_forbidden_problem()
    {
        using var client = fixture.CreateClient();
        var (access, _) = await SignIn(client, await CreateUser(client));
        using var response = await Send(client, HttpMethod.Get, "/api/_test/problems/restricted", bearer: access.AccessToken);

        await AssertProblem(response, HttpStatusCode.Forbidden);
        Assert.Empty(response.Headers.WwwAuthenticate);
    }

    [Fact]
    public async Task Only_the_configured_origin_receives_credentialed_cors_and_can_post_cookie_requests()
    {
        using var client = fixture.CreateClient();
        using var trusted = await Preflight(client, TrustedOrigin);
        Assert.Equal(TrustedOrigin, Assert.Single(trusted.Headers.GetValues("Access-Control-Allow-Origin")));
        Assert.Equal("true", Assert.Single(trusted.Headers.GetValues("Access-Control-Allow-Credentials")));
        using var untrusted = await Preflight(client, UntrustedOrigin);
        Assert.False(untrusted.Headers.Contains("Access-Control-Allow-Origin"));
        Assert.False(untrusted.Headers.Contains("Access-Control-Allow-Credentials"));

        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/logout");
        request.Headers.Add("Origin", UntrustedOrigin);
        using var response = await client.SendAsync(request);
        await AssertProblem(response, HttpStatusCode.Forbidden);
        Assert.False(response.Headers.Contains("Set-Cookie"));
    }

    [Fact]
    public async Task Concurrent_refresh_rotates_each_token_once_and_replay_does_not_revoke_the_winner()
    {
        using var client = fixture.CreateClient();
        var (_, oldCookie) = await SignIn(client, await CreateUser(client));
        var responses = await Task.WhenAll(Refresh(client, oldCookie), Refresh(client, oldCookie));
        using var winner = Assert.Single(responses, response => response.StatusCode == HttpStatusCode.OK);
        using var loser = Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Unauthorized);
        await AssertProblem(loser, HttpStatusCode.Unauthorized);
        Assert.False(loser.Headers.Contains("Set-Cookie"));
        var winningCookie = ReadCookie(winner);
        Assert.NotEqual(oldCookie.Value, winningCookie.Value);

        await using (var scope = fixture.Services.CreateAsyncScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var oldHash = Hash(oldCookie);
            var original = await context.RefreshTokens.SingleAsync(token => token.TokenHash == oldHash);
            Assert.NotNull(original.RevokedAtUtc);
            var tokens = await context.RefreshTokens.Where(token => token.UserId == original.UserId).ToListAsync();
            Assert.Equal(2, tokens.Count);
            Assert.Contains(tokens, token => token.Id == original.ReplacedByTokenId && token.TokenHash == Hash(winningCookie));
        }

        using var replay = await Refresh(client, oldCookie);
        await AssertProblem(replay, HttpStatusCode.Unauthorized);
        using var replacement = await Refresh(client, winningCookie);
        Assert.Equal(HttpStatusCode.OK, replacement.StatusCode);
    }

    [Fact]
    public async Task A_database_rollback_leaves_the_original_usable_without_a_replacement()
    {
        using var client = fixture.CreateClient();
        var (_, cookie) = await SignIn(client, await CreateUser(client));
        await using var scope = fixture.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var hash = Hash(cookie);
        var original = await context.RefreshTokens.AsNoTracking().SingleAsync(token => token.TokenHash == hash);
        await context.Database.ExecuteSqlRawAsync("""
            CREATE TRIGGER dbo.FailTestRotation ON dbo.RefreshTokens AFTER UPDATE AS
            BEGIN
                SET NOCOUNT ON;
                IF EXISTS (SELECT 1 FROM inserted WHERE ReplacedByTokenId IS NOT NULL)
                    THROW 51001, 'Forced integration-test rotation failure.', 1;
            END
            """);
        try
        {
            using var failure = await Refresh(client, cookie);
            await AssertProblem(failure, HttpStatusCode.InternalServerError);
        }
        finally
        {
            await context.Database.ExecuteSqlRawAsync("DROP TRIGGER dbo.FailTestRotation");
        }

        var saved = await context.RefreshTokens.AsNoTracking().SingleAsync(token => token.Id == original.Id);
        Assert.Null(saved.RevokedAtUtc);
        Assert.Null(saved.ReplacedByTokenId);
        Assert.Equal(1, await context.RefreshTokens.CountAsync(token => token.UserId == original.UserId));

        using var retry = await Refresh(client, cookie);
        Assert.Equal(HttpStatusCode.OK, retry.StatusCode);
    }

    [Fact]
    public async Task Refresh_rejects_missing_unknown_and_expired_tokens()
    {
        using var client = fixture.CreateClient();
        using var missing = await Refresh(client, null);
        await AssertProblem(missing, HttpStatusCode.Unauthorized);
        var unknown = new SetCookieHeaderValue(CookieName, RefreshTokenSecrets.Generate());
        using var unknownResponse = await Refresh(client, unknown);
        await AssertProblem(unknownResponse, HttpStatusCode.Unauthorized);

        var (_, cookie) = await SignIn(client, await CreateUser(client));
        fixture.Clock.Advance(TimeSpan.FromDays(7));
        using var expired = await Refresh(client, cookie);
        await AssertProblem(expired, HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task The_full_lifecycle_works_and_logout_accepts_an_expired_access_token()
    {
        using var client = fixture.CreateClient();
        var email = await CreateUser(client);
        var (access, cookie) = await SignIn(client, $"  {email.ToUpperInvariant()} ");
        Assert.True(cookie.Secure);
        Assert.True(cookie.HttpOnly);
        Assert.Equal(Microsoft.Net.Http.Headers.SameSiteMode.Strict, cookie.SameSite);
        Assert.Equal("/api/auth", cookie.Path.Value);
        Assert.False(cookie.Domain.HasValue);
        Assert.NotNull(cookie.Expires);
        Assert.InRange(cookie.Expires.Value, fixture.Clock.GetUtcNow().AddDays(7).AddSeconds(-1),
            fixture.Clock.GetUtcNow().AddDays(7));
        await AssertMe(client, access, email);
        using var createTask = new HttpRequestMessage(HttpMethod.Post, "/api/tasks")
        {
            Content = JsonContent.Create(new
            {
                title = "Accessible after refreshing",
                dueDateUtc = fixture.Clock.GetUtcNow().AddDays(1),
                priority = "Medium"
            })
        };
        createTask.Headers.Authorization = new AuthenticationHeaderValue("Bearer", access.AccessToken);
        using var created = await client.SendAsync(createTask);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var task = await created.Content.ReadFromJsonAsync<JsonElement>();

        using var renewedResponse = await Refresh(client, cookie);
        Assert.Equal(HttpStatusCode.OK, renewedResponse.StatusCode);
        var renewed = (await renewedResponse.Content.ReadFromJsonAsync<IssuedAccessToken>())!;
        var replacement = ReadCookie(renewedResponse);
        Assert.NotEqual(access.AccessToken, renewed.AccessToken);
        await AssertMe(client, renewed, email);
        using var taskWithReplacement = await Send(client, HttpMethod.Get, $"/api/tasks/{task.GetProperty("id").GetGuid()}",
            bearer: renewed.AccessToken);
        Assert.Equal(HttpStatusCode.OK, taskWithReplacement.StatusCode);

        fixture.Clock.Advance(TimeSpan.FromMinutes(15));
        using var expiredAccess = await Send(client, HttpMethod.Get, "/api/auth/me", bearer: renewed.AccessToken);
        await AssertProblem(expiredAccess, HttpStatusCode.Unauthorized);
        using var logout = await Send(client, HttpMethod.Post, "/api/auth/logout", replacement, renewed.AccessToken);
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        var cleared = ReadCookie(logout);
        Assert.Equal(replacement.Path, cleared.Path);
        Assert.Equal(replacement.Domain, cleared.Domain);
        Assert.Equal(replacement.SameSite, cleared.SameSite);
        Assert.Equal(replacement.Secure, cleared.Secure);
        Assert.Equal(replacement.HttpOnly, cleared.HttpOnly);
        Assert.True(cleared.Expires < fixture.Clock.GetUtcNow());
        using var repeat = await Send(client, HttpMethod.Post, "/api/auth/logout", replacement);
        Assert.Equal(HttpStatusCode.NoContent, repeat.StatusCode);
        using var rejected = await Refresh(client, replacement);
        await AssertProblem(rejected, HttpStatusCode.Unauthorized);
    }

    private string CreateInvalidJwt(string issue)
    {
        var now = fixture.Clock.GetUtcNow().UtcDateTime;
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(
            issue == "signature" ? new string('z', 40) : SqlServerFixture.TestSigningKey));
        var subject = issue == "subject" ? "not-a-guid" : Guid.NewGuid().ToString();
        return new JwtSecurityTokenHandler().CreateEncodedJwt(
            issue == "issuer" ? "wrong-issuer" : SqlServerFixture.TestIssuer,
            issue == "audience" ? "wrong-audience" : SqlServerFixture.TestAudience,
            new System.Security.Claims.ClaimsIdentity([new(JwtRegisteredClaimNames.Sub, subject)]),
            now.AddMinutes(-10), issue == "expired" ? now.AddSeconds(-1) : now.AddMinutes(5),
            now.AddMinutes(-10), new SigningCredentials(key, SecurityAlgorithms.HmacSha256));
    }

    private static string NewEmail() => $"test-{Guid.NewGuid():N}@example.com";

    private static Task<HttpResponseMessage> Register(HttpClient client, string email, string fullName = "Test User",
        string password = Password) => client.PostAsJsonAsync("/api/auth/register", new { fullName, email, password });

    private static Task<HttpResponseMessage> Login(HttpClient client, string email, string password = Password) =>
        client.PostAsJsonAsync("/api/auth/login", new { email, password });

    private static async Task<string> CreateUser(HttpClient client)
    {
        var email = NewEmail();
        using var response = await Register(client, email);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return email;
    }

    private static async Task<(IssuedAccessToken, SetCookieHeaderValue)> SignIn(HttpClient client, string email)
    {
        using var response = await Login(client, email);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var access = (await response.Content.ReadFromJsonAsync<IssuedAccessToken>())!;
        var cookie = ReadCookie(response);
        Assert.DoesNotContain(cookie.Value.Value!, await response.Content.ReadAsStringAsync());
        return (access, cookie);
    }

    private static SetCookieHeaderValue ReadCookie(HttpResponseMessage response)
    {
        var cookie = SetCookieHeaderValue.Parse(Assert.Single(response.Headers.GetValues("Set-Cookie")));
        Assert.Equal(CookieName, cookie.Name.Value);
        return cookie;
    }

    private static string Hash(SetCookieHeaderValue cookie) =>
        Convert.ToHexString(RefreshTokenSecrets.Hash(cookie.Value.Value!));

    private static Task<HttpResponseMessage> Refresh(HttpClient client, SetCookieHeaderValue? cookie) =>
        Send(client, HttpMethod.Post, "/api/auth/refresh", cookie);

    private static async Task<HttpResponseMessage> Send(HttpClient client, HttpMethod method, string path,
        SetCookieHeaderValue? cookie = null, string? bearer = null)
    {
        using var request = new HttpRequestMessage(method, path);
        if (cookie is not null)
        {
            request.Headers.Add("Cookie", $"{cookie.Name}={cookie.Value}");
        }

        if (bearer is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        }

        return await client.SendAsync(request);
    }

    private static async Task<HttpResponseMessage> Preflight(HttpClient client, string origin)
    {
        using var request = new HttpRequestMessage(HttpMethod.Options, "/api/auth/login");
        request.Headers.Add("Origin", origin);
        request.Headers.Add("Access-Control-Request-Method", "POST");
        request.Headers.Add("Access-Control-Request-Headers", "content-type");
        return await client.SendAsync(request);
    }

    private static void AssertBearerChallenge(HttpResponseMessage response)
    {
        var challenge = Assert.Single(response.Headers.WwwAuthenticate);
        Assert.Equal("Bearer", challenge.Scheme);
        Assert.Null(challenge.Parameter);
    }

    private static async Task<JsonElement> AssertProblem(HttpResponseMessage response, HttpStatusCode expected)
    {
        Assert.Equal(expected, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal((int)expected, problem.GetProperty("status").GetInt32());
        Assert.False(string.IsNullOrWhiteSpace(problem.GetProperty("traceId").GetString()));
        return problem;
    }

    private static async Task AssertMe(HttpClient client, IssuedAccessToken access, string email)
    {
        using var me = await Send(client, HttpMethod.Get, "/api/auth/me", bearer: access.AccessToken);
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        var json = await me.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(email, json.GetProperty("email").GetString());
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(access.AccessToken);
        Assert.Equal(Guid.Parse(jwt.Subject), json.GetProperty("id").GetGuid());
    }
}
