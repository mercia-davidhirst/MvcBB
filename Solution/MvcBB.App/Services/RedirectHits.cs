using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using MvcBB.Shared.Models.Authorization;
using MvcBB.Shared.Models.Redirect;

namespace MvcBB.App.Services
{
    /// <summary>
    /// Counts redirects as they are served, in memory, until
    /// <see cref="RedirectHitFlusher"/> reports them to the API in one batch.
    /// Counting costs a dictionary update, never a database call per request.
    /// </summary>
    public sealed class RedirectHitCounter
    {
        private readonly object _gate = new();
        private readonly Dictionary<int, (long Count, DateTime LastUtc)> _pending = new();
        private readonly bool _enabled;

        public RedirectHitCounter(IOptions<RedirectOptions> options)
        {
            _enabled = options.Value.RecordHits;
        }

        public void Record(int ruleId, DateTime nowUtc)
        {
            if (!_enabled)
            {
                return;
            }

            lock (_gate)
            {
                _pending.TryGetValue(ruleId, out var current);
                _pending[ruleId] = (current.Count + 1, nowUtc > current.LastUtc ? nowUtc : current.LastUtc);
            }
        }

        /// <summary>Takes the hits counted so far, leaving the counter empty.</summary>
        public IReadOnlyList<RedirectHitModel> Drain()
        {
            lock (_gate)
            {
                var hits = _pending
                    .Select(p => new RedirectHitModel { Id = p.Key, Count = p.Value.Count, LastHitAt = p.Value.LastUtc })
                    .ToList();
                _pending.Clear();
                return hits;
            }
        }

        /// <summary>Puts back hits that couldn't be reported, to be sent with the next batch.</summary>
        public void Restore(IEnumerable<RedirectHitModel> hits)
        {
            lock (_gate)
            {
                foreach (var hit in hits)
                {
                    _pending.TryGetValue(hit.Id, out var current);
                    _pending[hit.Id] = (current.Count + hit.Count, hit.LastHitAt > current.LastUtc ? hit.LastHitAt : current.LastUtc);
                }
            }
        }
    }

    /// <summary>
    /// Reports counted redirect hits to the API every so often, and once more
    /// when the App shuts down. It signs in with the App's own service token
    /// (the only one the API accepts hits from), so nobody else can alter the
    /// counts. A report that fails is kept and retried with the next one.
    /// </summary>
    public sealed class RedirectHitFlusher : BackgroundService
    {
        private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

        private readonly RedirectHitCounter _counter;
        private readonly IHttpClientFactory _clients;
        private readonly IConfiguration _configuration;
        private readonly RedirectOptions _options;
        private readonly ILogger<RedirectHitFlusher> _logger;
        private string? _token;
        private DateTime _tokenExpiresUtc;

        public RedirectHitFlusher(RedirectHitCounter counter, IHttpClientFactory clients, IConfiguration configuration,
            IOptions<RedirectOptions> options, ILogger<RedirectHitFlusher> logger)
        {
            _counter = counter;
            _clients = clients;
            _configuration = configuration;
            _options = options.Value;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            if (!_options.Enabled || !_options.RecordHits)
            {
                return;
            }

            using var timer = new PeriodicTimer(_options.EffectiveHitReportInterval);
            try
            {
                while (await timer.WaitForNextTickAsync(stoppingToken))
                {
                    await FlushAsync(stoppingToken);
                }
            }
            catch (OperationCanceledException)
            {
                // Shutting down.
            }
        }

        public override async Task StopAsync(CancellationToken cancellationToken)
        {
            await base.StopAsync(cancellationToken);

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(5));
            await FlushAsync(timeout.Token);
        }

        /// <summary>Reports the hits counted so far. Returns false when there were some and they couldn't be sent.</summary>
        public async Task<bool> FlushAsync(CancellationToken cancellationToken)
        {
            var hits = _counter.Drain();
            if (hits.Count == 0)
            {
                return true;
            }

            try
            {
                var token = await GetServiceTokenAsync(cancellationToken);
                var client = _clients.CreateClient("MvcBBApi");
                using var request = new HttpRequestMessage(HttpMethod.Post, "api/redirects/hits")
                {
                    Content = new StringContent(JsonSerializer.Serialize(hits), Encoding.UTF8, "application/json")
                };
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                using var response = await client.SendAsync(request, cancellationToken);
                if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
                {
                    _token = null;
                }

                response.EnsureSuccessStatusCode();
                return true;
            }
            catch (Exception ex)
            {
                _counter.Restore(hits);
                _logger.LogDebug(ex, "Couldn't report {Count} redirect hit(s) to the API; will retry.", hits.Count);
                return false;
            }
        }

        private async Task<string> GetServiceTokenAsync(CancellationToken cancellationToken)
        {
            if (_token != null && DateTime.UtcNow < _tokenExpiresUtc - TimeSpan.FromMinutes(1))
            {
                return _token;
            }

            var credentials = new LoginRequest
            {
                Username = _configuration["Api:ClientId"] ?? string.Empty,
                Password = _configuration["Api:ClientSecret"] ?? string.Empty
            };
            var client = _clients.CreateClient("MvcBBApi");
            using var content = new StringContent(JsonSerializer.Serialize(credentials), Encoding.UTF8, "application/json");
            using var response = await client.PostAsync("api/auth/token", content, cancellationToken);
            response.EnsureSuccessStatusCode();

            var json = await response.Content.ReadAsStringAsync(cancellationToken);
            var login = JsonSerializer.Deserialize<LoginResponse>(json, JsonOptions)
                ?? throw new InvalidOperationException("The API returned no service token.");
            _token = login.Token;
            _tokenExpiresUtc = login.ExpiresAt.Kind == DateTimeKind.Local ? login.ExpiresAt.ToUniversalTime() : login.ExpiresAt;
            return _token;
        }
    }
}
