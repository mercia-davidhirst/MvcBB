using System.Net;
using MvcBB.App.Interfaces;

namespace MvcBB.App.Services
{
    /// <summary>
    /// The one place that decides which IP address a request came from, for
    /// everything that records one (Traffic, "Who's online", sign-in, session
    /// renewal, Turnstile). Normally that is the connection's remote address.
    /// When an admin has switched on "Behind Cloudflare" (Admin > Settings) every
    /// connection comes from a Cloudflare proxy, so the visitor's own address is
    /// read from the CF-Connecting-IP header instead. The header is only trusted
    /// while that switch is on, and a missing or invalid one falls back to the
    /// connection's address. See <see cref="ClientIpMiddleware"/>.
    /// </summary>
    public sealed class ClientIpResolver
    {
        public const string HeaderName = "CF-Connecting-IP";

        /// <summary>Where the resolved address is kept for the rest of the request.</summary>
        public const string ItemKey = "MvcBB.App.ClientIp";

        private static readonly TimeSpan RefreshEvery = TimeSpan.FromSeconds(60);
        private static readonly TimeSpan RetryAfterFailure = TimeSpan.FromSeconds(15);

        private readonly IServiceScopeFactory _scopes;
        private readonly TimeProvider _time;
        private readonly SemaphoreSlim _gate = new(1, 1);
        private volatile bool _behindCloudflare;
        private DateTimeOffset _nextRefresh = DateTimeOffset.MinValue;

        public ClientIpResolver(IServiceScopeFactory scopes, TimeProvider time)
        {
            _scopes = scopes;
            _time = time;
        }

        /// <summary>Whether the setting is currently on (as last read).</summary>
        public bool BehindCloudflare => _behindCloudflare;

        /// <summary>Applies a just-saved setting straight away.</summary>
        public void Set(bool behindCloudflare)
        {
            _behindCloudflare = behindCloudflare;
            _nextRefresh = _time.GetUtcNow() + RefreshEvery;
        }

        /// <summary>
        /// Re-reads the setting if it has not been read for a minute (so a change
        /// made on another server is picked up). A failure keeps the last known value.
        /// </summary>
        public async Task EnsureFreshAsync()
        {
            if (_time.GetUtcNow() < _nextRefresh)
            {
                return;
            }

            await _gate.WaitAsync();
            try
            {
                if (_time.GetUtcNow() < _nextRefresh)
                {
                    return;
                }

                try
                {
                    using var scope = _scopes.CreateScope();
                    var settings = await scope.ServiceProvider.GetRequiredService<ISettingsService>().GetDisplaySettingsAsync();
                    _behindCloudflare = settings.BehindCloudflare;
                    _nextRefresh = _time.GetUtcNow() + RefreshEvery;
                }
                catch
                {
                    _nextRefresh = _time.GetUtcNow() + RetryAfterFailure;
                }
            }
            finally
            {
                _gate.Release();
            }
        }

        /// <summary>The visitor's address as it should be recorded; null when unknown.</summary>
        public IPAddress? Resolve(HttpContext context)
        {
            var remote = context.Connection.RemoteIpAddress;

            if (_behindCloudflare
                && context.Request.Headers.TryGetValue(HeaderName, out var values)
                && values.Count == 1
                && IPAddress.TryParse(values[0]?.Trim(), out var forwarded))
            {
                return Normalise(forwarded);
            }

            return remote;
        }

        private static IPAddress Normalise(IPAddress address) =>
            address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
    }

    /// <summary>
    /// Works out the client address once per request, early, so everything after
    /// it (including authentication) reads the same answer via
    /// <see cref="ClientIpExtensions.GetClientIp"/>.
    /// </summary>
    public class ClientIpMiddleware
    {
        private readonly RequestDelegate _next;
        private readonly ClientIpResolver _resolver;

        public ClientIpMiddleware(RequestDelegate next, ClientIpResolver resolver)
        {
            _next = next;
            _resolver = resolver;
        }

        public async Task InvokeAsync(HttpContext context)
        {
            try
            {
                await _resolver.EnsureFreshAsync();
                var ip = _resolver.Resolve(context);
                if (ip != null)
                {
                    context.Items[ClientIpResolver.ItemKey] = ip;
                }
            }
            catch
            {
                // Never break a page over this; callers fall back to the connection's address.
            }

            await _next(context);
        }
    }

    public static class ClientIpExtensions
    {
        /// <summary>
        /// The visitor's IP address (see <see cref="ClientIpResolver"/>): use this,
        /// not <c>Connection.RemoteIpAddress</c>, wherever an address is recorded or acted on.
        /// </summary>
        public static IPAddress? GetClientIp(this HttpContext context) =>
            context.Items.TryGetValue(ClientIpResolver.ItemKey, out var value) && value is IPAddress ip
                ? ip
                : context.Connection.RemoteIpAddress;

        public static string? GetClientIpString(this HttpContext context) => context.GetClientIp()?.ToString();
    }
}
