using System.Text.Json;
using Microsoft.Extensions.Options;
using MvcBB.Shared.Models.Redirect;
using MvcBB.Shared.Services;

namespace MvcBB.App.Services
{
    /// <summary>Where the redirect middleware gets the enabled rules.</summary>
    public interface IRedirectRuleSource
    {
        Task<IReadOnlyList<RedirectRuleModel>> GetEnabledAsync(CancellationToken cancellationToken);
    }

    /// <summary>Reads the enabled rules from MvcBB.API. They're public, so no sign-in is needed.</summary>
    public sealed class ApiRedirectRuleSource : IRedirectRuleSource
    {
        private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };
        private readonly IHttpClientFactory _clients;

        public ApiRedirectRuleSource(IHttpClientFactory clients) => _clients = clients;

        public async Task<IReadOnlyList<RedirectRuleModel>> GetEnabledAsync(CancellationToken cancellationToken)
        {
            // A fresh client every time, so it never carries a member's token.
            var client = _clients.CreateClient("MvcBBApi");
            using var response = await client.GetAsync("api/redirects/active", cancellationToken);
            response.EnsureSuccessStatusCode();
            var json = await response.Content.ReadAsStringAsync(cancellationToken);
            return JsonSerializer.Deserialize<List<RedirectRuleModel>>(json, JsonOptions) ?? new List<RedirectRuleModel>();
        }
    }

    /// <summary>
    /// The compiled redirect rules, kept in memory. They're fetched from the
    /// API on first use and again once <see cref="RedirectOptions.CacheMinutes"/>
    /// have passed, and straight away after <see cref="Invalidate"/>, which
    /// every create, edit, delete and enable/disable calls. If the API can't
    /// be reached the rules already held (if any) stay in use and it's tried
    /// again a minute later, so an API outage never slows or breaks the pages.
    /// </summary>
    public sealed class RedirectRuleCache
    {
        private static readonly TimeSpan FailureBackoff = TimeSpan.FromMinutes(1);
        private static readonly TimeSpan LoadTimeout = TimeSpan.FromSeconds(5);

        private readonly IRedirectRuleSource _source;
        private readonly RedirectOptions _options;
        private readonly TimeProvider _time;
        private readonly ILogger<RedirectRuleCache> _logger;
        private readonly SemaphoreSlim _loading = new(1, 1);
        private RedirectRuleMatcher? _matcher;
        private long _expiresTicks;
        private int _generation;

        public RedirectRuleCache(IRedirectRuleSource source, IOptions<RedirectOptions> options, TimeProvider time, ILogger<RedirectRuleCache> logger)
        {
            _source = source;
            _options = options.Value;
            _time = time;
            _logger = logger;
        }

        public async ValueTask<RedirectRuleMatcher> GetMatcherAsync(CancellationToken cancellationToken)
        {
            var matcher = Volatile.Read(ref _matcher);
            if (matcher != null && IsFresh())
            {
                return matcher;
            }

            await _loading.WaitAsync(cancellationToken);
            try
            {
                matcher = Volatile.Read(ref _matcher);
                if (matcher != null && IsFresh())
                {
                    return matcher;
                }

                var generation = Volatile.Read(ref _generation);
                try
                {
                    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                    timeout.CancelAfter(LoadTimeout);
                    var rules = await _source.GetEnabledAsync(timeout.Token);
                    matcher = RedirectRuleMatcher.Create(rules);
                    Volatile.Write(ref _matcher, matcher);

                    // A rule changed while this was loading, so what was read may already be out of date.
                    SetExpiry(generation == Volatile.Read(ref _generation) ? _options.EffectiveCacheDuration : TimeSpan.Zero);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Couldn't load the redirect rules from the API; {Action}.",
                        _matcher == null ? "redirects are off until it can" : "keeping the rules already loaded");
                    matcher = _matcher ?? RedirectRuleMatcher.Empty;
                    Volatile.Write(ref _matcher, matcher);
                    SetExpiry(FailureBackoff);
                }

                return matcher;
            }
            finally
            {
                _loading.Release();
            }
        }

        /// <summary>Drops the rules held, so the next request fetches them again. Call after any change to a rule.</summary>
        public void Invalidate()
        {
            Interlocked.Increment(ref _generation);
            Interlocked.Exchange(ref _expiresTicks, 0);
        }

        private bool IsFresh() => _time.GetUtcNow().UtcTicks < Interlocked.Read(ref _expiresTicks);

        private void SetExpiry(TimeSpan from) =>
            Interlocked.Exchange(ref _expiresTicks, (_time.GetUtcNow() + from).UtcTicks);
    }
}
