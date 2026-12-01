using Microsoft.Extensions.Options;

namespace MvcBB.App.Services
{
    /// <summary>The "Traffic" section of the App's configuration.</summary>
    public sealed class TrafficLogOptions
    {
        public const string SectionName = "Traffic";

        public const int MinEntries = 100;
        public const int MaxAllowedEntries = 20_000;
        public const int MaxRetentionHours = 168;

        /// <summary>Off, no request details are kept at all.</summary>
        public bool Enabled { get; set; } = true;

        /// <summary>How many requests are kept; the oldest go first.</summary>
        public int MaxEntries { get; set; } = 5_000;

        /// <summary>Requests older than this are dropped, however few there are.</summary>
        public int RetentionHours { get; set; } = 24;
    }

    /// <summary>One request, as listed on the admin Traffic page.</summary>
    public sealed record TrafficEntry
    {
        public required DateTime TimeUtc { get; init; }
        public required OnlineVisitorKind Kind { get; init; }

        /// <summary>See <see cref="VisitorIdentity.Key"/>.</summary>
        public required string VisitorKey { get; init; }

        public string? UserId { get; init; }

        /// <summary>The member's username or the bot's name; null for a guest.</summary>
        public string? Name { get; init; }

        public string IpAddress { get; init; } = string.Empty;
        public string UserAgent { get; init; } = string.Empty;
        public string Method { get; init; } = string.Empty;
        public string Path { get; init; } = string.Empty;

        /// <summary>The query string with all but harmless values hidden - see <see cref="TrafficRedaction"/>.</summary>
        public string Query { get; init; } = string.Empty;

        public string Referrer { get; init; } = string.Empty;
        public int StatusCode { get; init; }
        public int DurationMs { get; init; }

        /// <summary>Whether this request counted its visitor on the "Who's online" card.</summary>
        public bool CountedAsOnline { get; init; }
    }

    /// <summary>
    /// The most recent requests, for the admin Traffic page. Kept only in the
    /// App's memory (a singleton): it is bounded by both a number of requests
    /// and an age (see <see cref="TrafficLogOptions"/>), starts empty after a
    /// restart, and nothing is written to disk or the database. Each App
    /// instance holds only its own requests.
    /// </summary>
    public sealed class TrafficLog
    {
        private readonly Queue<TrafficEntry> _entries = new();
        private readonly object _lock = new();

        public TrafficLog(IOptions<TrafficLogOptions> options)
        {
            var value = options.Value;
            Enabled = value.Enabled;
            MaxEntries = Math.Clamp(value.MaxEntries, TrafficLogOptions.MinEntries, TrafficLogOptions.MaxAllowedEntries);
            Retention = TimeSpan.FromHours(Math.Clamp(value.RetentionHours, 1, TrafficLogOptions.MaxRetentionHours));
        }

        public bool Enabled { get; }
        public int MaxEntries { get; }
        public TimeSpan Retention { get; }

        public void Add(TrafficEntry entry, DateTime nowUtc)
        {
            if (!Enabled)
            {
                return;
            }

            lock (_lock)
            {
                _entries.Enqueue(entry);
                Prune(nowUtc);
            }
        }

        /// <summary>The requests still within the limits, newest first.</summary>
        public IReadOnlyList<TrafficEntry> GetEntries(DateTime nowUtc)
        {
            TrafficEntry[] copy;
            lock (_lock)
            {
                Prune(nowUtc);
                copy = _entries.ToArray();
            }

            // Entries are added as requests finish, so a slow one can sit
            // behind newer ones: filter and sort rather than trust the order.
            var cutoff = nowUtc - Retention;
            return copy.Where(e => e.TimeUtc >= cutoff).OrderByDescending(e => e.TimeUtc).ToList();
        }

        public void Clear()
        {
            lock (_lock)
            {
                _entries.Clear();
            }
        }

        private void Prune(DateTime nowUtc)
        {
            var cutoff = nowUtc - Retention;
            while (_entries.Count > 0 && (_entries.Count > MaxEntries || _entries.Peek().TimeUtc < cutoff))
            {
                _entries.Dequeue();
            }
        }
    }
}
