using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using MvcBB.API.Services;
using MvcBB.App.Services;
using MvcBB.Shared.Models.User;

namespace MvcBB.Tests;

public class CookieSessionValidatorTests
{
    private static readonly string Jwt = new JwtTokenService(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Jwt:SecretKey"] = "a-test-secret-key-that-is-long-enough-for-hmac" })
            .Build())
        .CreateUserToken(new User { Id = 7, Username = "Remembered", Email = "r@example.com", PasswordHash = "hash", Role = UserRole.User });

    // A null status means the API can't be reached.
    private sealed class FakeApi(HttpStatusCode? session, HttpStatusCode? refresh) : HttpMessageHandler, IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(this, disposeHandler: false) { BaseAddress = new Uri("https://api.test/") };

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var isRefresh = request.RequestUri!.AbsolutePath.EndsWith("/refresh");
            var status = (isRefresh ? refresh : session) ?? throw new HttpRequestException("No connection.");
            var response = new HttpResponseMessage(status);
            if (isRefresh && status == HttpStatusCode.OK)
            {
                response.Content = JsonContent.Create(SignIn("refresh-2", DateTime.UtcNow.AddHours(1)));
            }
            return Task.FromResult(response);
        }
    }

    private static UserAuthResponse SignIn(string? refresh, DateTime expiresAt) => new()
    {
        Token = Jwt,
        ExpiresAt = expiresAt,
        RefreshToken = refresh,
        RefreshTokenExpiresAt = refresh == null ? null : DateTime.UtcNow.AddDays(30),
        User = new UserResponse { Id = 7, Username = "Remembered", Email = "r@example.com", Role = UserRole.User }
    };

    private static async Task<(CookieValidatePrincipalContext Context, bool CookieDeleted)> Validate(
        FakeApi api, UserAuthResponse signIn, CancellationToken requestAborted = default)
    {
        var authentication = new ApiTokenIdentityTests.SignOutRecorder();
        using var cache = new MemoryCache(new MemoryCacheOptions());
        using var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IHttpClientFactory>(api)
            .AddSingleton<IAuthenticationService>(authentication)
            .AddSingleton(new SessionRefresher(api, cache, NullLogger<SessionRefresher>.Instance))
            .BuildServiceProvider();
        var httpContext = new DefaultHttpContext { RequestServices = services, RequestAborted = requestAborted };
        var ticket = new AuthenticationTicket(SessionCookie.CreatePrincipal(signIn),
            SessionCookie.CreateProperties(SessionTokens.From(signIn)), CookieAuthenticationDefaults.AuthenticationScheme);
        var context = new CookieValidatePrincipalContext(httpContext,
            new AuthenticationScheme(CookieAuthenticationDefaults.AuthenticationScheme, null, typeof(CookieAuthenticationHandler)),
            new CookieAuthenticationOptions(), ticket);

        await CookieSessionValidator.ValidateAsync(context);

        return (context, authentication.SignedOut);
    }

    [Fact]
    public async Task Validate_StillRenewsWhenTheBrowserHasGivenUpOnTheRequest()
    {
        var (context, _) = await Validate(new FakeApi(HttpStatusCode.NoContent, HttpStatusCode.OK),
            SignIn("refresh-1", DateTime.UtcNow.AddMinutes(-1)), new CancellationToken(canceled: true));

        Assert.True(context.ShouldRenew);
        Assert.Equal("refresh-2", SessionCookie.GetRefreshToken(context.Principal!));
        Assert.True(context.Properties.IsPersistent);
    }

    [Theory]
    // Unreachable, or answering with neither a yes nor a no.
    [InlineData(null)]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    public async Task Validate_IgnoresAnUnconfirmedSignInButKeepsTheCookie(HttpStatusCode? session)
    {
        var (context, cookieDeleted) = await Validate(new FakeApi(session, session),
            SignIn(null, DateTime.UtcNow.AddHours(1)));

        Assert.Null(context.Principal);
        Assert.False(cookieDeleted);
        Assert.False(context.ShouldRenew);
    }

    [Theory]
    // The token has run out and the API can't say whether it may be renewed.
    [InlineData(null)]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.Conflict)]
    public async Task Validate_KeepsARememberedCookieItCannotRenewYet(HttpStatusCode? refresh)
    {
        var (context, cookieDeleted) = await Validate(new FakeApi(HttpStatusCode.Unauthorized, refresh),
            SignIn("refresh-1", DateTime.UtcNow.AddMinutes(-1)));

        Assert.Null(context.Principal);
        Assert.False(cookieDeleted);
    }

    [Fact]
    public async Task Validate_AcceptsAConfirmedTokenEvenIfRenewingItFailed()
    {
        var (context, cookieDeleted) = await Validate(new FakeApi(HttpStatusCode.NoContent, HttpStatusCode.InternalServerError),
            SignIn("refresh-1", DateTime.UtcNow.AddMinutes(2)));

        Assert.NotNull(context.Principal);
        Assert.False(cookieDeleted);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("refresh-1")]
    public async Task Validate_DeletesTheCookieWhenTheApiRefusesTheSession(string? refresh)
    {
        var (context, cookieDeleted) = await Validate(new FakeApi(HttpStatusCode.Unauthorized, HttpStatusCode.Unauthorized),
            SignIn(refresh, DateTime.UtcNow.AddHours(1)));

        Assert.Null(context.Principal);
        Assert.True(cookieDeleted);
    }
}
