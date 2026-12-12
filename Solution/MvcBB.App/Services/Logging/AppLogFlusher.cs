using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using MvcBB.Shared.Models.Authorization;
using MvcBB.Shared.Models.Logging;

namespace MvcBB.App.Services.Logging
{
    /// <summary>Delivers queued entries to the API. Returns true only when they were stored.</summary>
    public interface IAppLogSender
    {
        Task<bool> SendAsync(IReadOnlyList<AppLogEntry> entries, CancellationToken cancellationToken);
    }

    /// <summary>
    /// Sends entries to POST api/logs with the App's own service token (the only
    /// one the API accepts them from). Any failure - the API isn't up yet, the
    /// token is refused, or the API couldn't reach its database (a 5xx) - is a
    /// false, so the entries stay queued for the next try.
    /// </summary>
    public sealed class ApiAppLogSender : IAppLogSender
    {
        private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

        private readonly IHttpClientFactory _clients;
        private readonly IConfiguration _configuration;
        private string? _token;
        private DateTime _tokenExpiresUtc;

        public ApiAppLogSender(IHttpClientFactory clients, IConfiguration configuration)
        {
            _clients = clients;
            _configuration = configuration;
        }

        public async Task<bool> SendAsync(IReadOnlyList<AppLogEntry> entries, CancellationToken cancellationToken)
        {
            try
            {
                var token = await GetServiceTokenAsync(cancellationToken);
                var client = _clients.CreateClient("MvcBBApi");
                using var request = new HttpRequestMessage(HttpMethod.Post, "api/logs")
                {
                    Content = new StringContent(JsonSerializer.Serialize(entries), Encoding.UTF8, "application/json")
                };
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                using var response = await client.SendAsync(request, cancellationToken);
                if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
                {
                    _token = null;
                }

                return response.IsSuccessStatusCode;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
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

    /// <summary>
    /// Sends the queued warnings and errors to the API every few seconds, and
    /// once more when the App shuts down. Entries logged before the API answers
    /// (such as the startup warnings) wait in the queue and go as soon as it does.
    /// If the API, or the database behind it, still hasn't taken an entry after
    /// <see cref="AppLogOptions.HoldForMinutes"/>, it is written to the Windows
    /// Event Log instead (and so is anything still queued when the App stops), so
    /// it isn't lost.
    /// </summary>
    public sealed class AppLogFlusher : BackgroundService
    {
        public const int BatchSize = 100;

        private readonly AppLogQueue _queue;
        private readonly IAppLogSender _sender;
        private readonly IEventLogWriter _eventLog;
        private readonly TimeProvider _time;
        private readonly AppLogOptions _options;

        public AppLogFlusher(AppLogQueue queue, IAppLogSender sender, IEventLogWriter eventLog, TimeProvider time, IOptions<AppLogOptions> options)
        {
            _queue = queue;
            _sender = sender;
            _eventLog = eventLog;
            _time = time;
            _options = options.Value;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            if (!_options.Enabled)
            {
                return;
            }

            try
            {
                while (!stoppingToken.IsCancellationRequested)
                {
                    await FlushAsync(stoppingToken);
                    await Task.Delay(_options.EffectiveSendEvery, _time, stoppingToken);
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
            if (!_options.Enabled)
            {
                return;
            }

            // One last try, then whatever is left goes to the Event Log.
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(5));
            try
            {
                await FlushAsync(timeout.Token);
            }
            catch (OperationCanceledException)
            {
            }

            SpillToEventLog(_queue.Peek(int.MaxValue));
        }

        /// <summary>
        /// Sends what is queued, a batch at a time, until it is all sent or a batch
        /// fails. Then anything that has waited longer than the hold time goes to
        /// the Event Log. Returns how many entries reached the API.
        /// </summary>
        public async Task<int> FlushAsync(CancellationToken cancellationToken)
        {
            var sent = 0;
            while (true)
            {
                var batch = _queue.Peek(BatchSize);
                if (batch.Count == 0)
                {
                    return sent;
                }

                if (!await _sender.SendAsync(batch, cancellationToken))
                {
                    break;
                }

                _queue.Remove(batch);
                sent += batch.Count;
            }

            var cutoff = _time.GetUtcNow().UtcDateTime - _options.EffectiveHoldFor;
            var overdue = _queue.Peek(int.MaxValue).Where(e => e.CreatedAt <= cutoff).ToList();
            SpillToEventLog(overdue);
            return sent;
        }

        // Removed from the queue whether or not the Event Log took them: it is
        // the last resort, and holding them longer would only fill the queue.
        private void SpillToEventLog(IReadOnlyCollection<AppLogEntry> entries)
        {
            if (entries.Count == 0)
            {
                return;
            }

            foreach (var entry in entries)
            {
                _eventLog.Write(entry);
            }

            _queue.Remove(entries);
        }
    }
}
