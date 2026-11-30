using System.Net;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MvcBB.API.Services;
using MvcBB.App.Services;
using MvcBB.Shared.Models.User;

namespace MvcBB.Tests;

public class ApiTokenIdentityTests
{
    private static readonly JwtTokenService Jwt = new(new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?> { ["Jwt:SecretKey"] = "a-test-secret-key-that-is-long-enough-for-hmac" })
        .Build());

    // A token as the API really writes it.
    private static string Token(string username = "Member", UserRole role = UserRole.User) =>
        Jwt.CreateUserToken(new User { Id = 7, Username = username, Email = "m@example.com", PasswordHash = "hash", Role = role });

    private static ClaimsPrincipal SignedIn(string token, string username = "Member", UserRole role = UserRole.User, int id = 7) =>
        SessionCookie.CreatePrincipal(new UserAuthResponse
        {
            Token = token,
            ExpiresAt = DateTime.UtcNow.AddHours(1),
            User = new UserResponse { Id = id, Username = username, Email = "m@example.com", Role = role }
        });

    // An API that accepts any token it's asked about.
    private sealed class AcceptingApi : HttpMessageHandler, IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(this, disposeHandler: false) { BaseAddress = new Uri("https://api.test/") };

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.NoContent));
    }

    internal sealed class SignOutRecorder : IAuthenticationService
    {
        public bool SignedOut { get; private set; }

        public Task SignOutAsync(HttpContext context, string? scheme, AuthenticationProperties? properties)
        {
            SignedOut = true;
            return Task.CompletedTask;
        }

        public Task<AuthenticateResult> AuthenticateAsync(HttpContext context, string? scheme) => throw new NotSupportedException();
        public Task ChallengeAsync(HttpContext context, string? scheme, AuthenticationProperties? properties) => throw new NotSupportedException();
        public Task ForbidAsync(HttpContext context, string? scheme, AuthenticationProperties? properties) => throw new NotSupportedException();
        public Task SignInAsync(HttpContext context, string? scheme, ClaimsPrincipal principal, AuthenticationProperties? properties) => throw new NotSupportedException();
    }

    private static async Task<(bool Accepted, bool SignedOut)> Validate(ClaimsPrincipal principal)
    {
        var authentication = new SignOutRecorder();
        using var services = new ServiceCollection()
            .AddSingleton<IHttpClientFactory>(new AcceptingApi())
            .AddSingleton<IAuthenticationService>(authentication)
            .BuildServiceProvider();
        var context = new CookieValidatePrincipalContext(new DefaultHttpContext { RequestServices = services },
            new AuthenticationScheme(CookieAuthenticationDefaults.AuthenticationScheme, null, typeof(CookieAuthenticationHandler)),
            new CookieAuthenticationOptions(),
            new AuthenticationTicket(principal, CookieAuthenticationDefaults.AuthenticationScheme));

        await CookieSessionValidator.ValidateAsync(context);

        return (context.Principal != null, authentication.SignedOut);
    }

    [Theory]
    [InlineData(UserRole.User)]
    [InlineData(UserRole.Administrator)]
    public async Task Validate_AcceptsACookieThatMatchesItsToken(UserRole role)
    {
        var result = await Validate(SignedIn(Token(role: role), role: role));

        Assert.Equal((true, false), result);
    }

    [Theory]
    [InlineData("Member", UserRole.Administrator, 7)]
    [InlineData("SomeoneElse", UserRole.User, 7)]
    [InlineData("member", UserRole.User, 7)]
    [InlineData("Member", UserRole.User, 1)]
    public async Task Validate_RejectsACookieThatDisagreesWithItsToken(string username, UserRole role, int id)
    {
        var result = await Validate(SignedIn(Token(), username, role, id));

        Assert.Equal((false, true), result);
    }

    [Fact]
    public async Task Validate_RejectsAnExtraRoleClaim()
    {
        var principal = SignedIn(Token());
        ((ClaimsIdentity)principal.Identity!).AddClaim(new Claim(ClaimTypes.Role, nameof(UserRole.Administrator)));

        Assert.Equal((false, true), await Validate(principal));
    }

    [Fact]
    public async Task Validate_RejectsASecondIdentity()
    {
        var principal = SignedIn(Token());
        principal.AddIdentity(new ClaimsIdentity(new[] { new Claim("rank", nameof(UserRole.Administrator)) }, "extra", null, "rank"));

        Assert.Equal((false, true), await Validate(principal));
    }

    [Fact]
    public async Task Validate_RejectsRolesReadFromAnotherClaim()
    {
        var claims = SignedIn(Token()).Claims.Append(new Claim("rank", nameof(UserRole.Administrator)));
        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme, null, "rank"));

        Assert.Equal((false, true), await Validate(principal));
    }

    [Theory]
    [InlineData("not-a-token")]
    [InlineData("aaa.bbb.ccc")]
    public async Task Validate_RejectsAnUnreadableToken(string token)
    {
        Assert.Equal((false, true), await Validate(SignedIn(token)));
    }

    [Fact]
    public async Task WithTokens_FollowsAChangedUsernameSoTheSessionCarriesOn()
    {
        var before = SignedIn(Token());

        var after = SessionCookie.WithTokens(before, new SessionTokens(Token("Renamed"), DateTime.UtcNow.AddHours(1), null, null));

        Assert.Equal("Renamed", after.Identity!.Name);
        Assert.Equal((true, false), await Validate(after));
    }
}
