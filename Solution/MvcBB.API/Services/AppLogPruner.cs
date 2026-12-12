using MvcBB.Shared.Interfaces;

namespace MvcBB.API.Services
{
    /// <summary>
    /// Deletes App log entries older than the retention period (30 days unless
    /// AppLog:RetentionDays says otherwise), once at startup and then once a day,
    /// so the log table can't grow without limit.
    /// </summary>
    public class AppLogPruner : BackgroundService
    {
        public const int DefaultRetentionDays = 30;

        private static readonly TimeSpan Interval = TimeSpan.FromHours(24);

        private readonly IServiceScopeFactory _scopeFactory;
        private readonly TimeProvider _timeProvider;
        private readonly ILogger<AppLogPruner> _logger;
        private readonly TimeSpan _retention;

        public AppLogPruner(IServiceScopeFactory scopeFactory, TimeProvider timeProvider, IConfiguration configuration, ILogger<AppLogPruner> logger)
        {
            _scopeFactory = scopeFactory;
            _timeProvider = timeProvider;
            _logger = logger;
            _retention = TimeSpan.FromDays(RetentionDays(configuration["AppLog:RetentionDays"]));
        }

        /// <summary>The configured number of days, 1 to 3650; anything missing or invalid gives the default.</summary>
        public static int RetentionDays(string? configured) =>
            int.TryParse(configured, out var days) && days >= 1 ? Math.Min(days, 3650) : DefaultRetentionDays;

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                Prune();
                try
                {
                    await Task.Delay(Interval, _timeProvider, stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
        }

        public int Prune()
        {
            try
            {
                var cutoff = _timeProvider.GetUtcNow().UtcDateTime - _retention;
                using var scope = _scopeFactory.CreateScope();
                var repository = scope.ServiceProvider.GetRequiredService<IAppLogRepository>();
                var removed = repository.Prune(cutoff);
                if (removed > 0)
                {
                    _logger.LogInformation("Removed {Count} old App log entr(ies)", removed);
                }
                return removed;
            }
            catch (Exception ex)
            {
                // E.g. the database isn't reachable yet (or not upgraded) - try again tomorrow.
                _logger.LogError(ex, "Couldn't prune old App log entries");
                return 0;
            }
        }
    }
}
