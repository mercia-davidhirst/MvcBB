namespace MvcBB.App.Services.Logging
{
    /// <summary>
    /// The App's "AppLog" settings (appsettings.json): which of its own warnings
    /// and errors are reported to the API to be kept in the database and read on
    /// Admin &gt; Logs.
    /// </summary>
    public sealed class AppLogOptions
    {
        public const string SectionName = "AppLog";

        /// <summary>Turn the whole thing off by setting this to false.</summary>
        public bool Enabled { get; set; } = true;

        /// <summary>The lowest level reported: Warning (the default), Error or Critical.</summary>
        public string MinimumLevel { get; set; } = "Warning";

        /// <summary>How many entries wait to be sent. When more pile up (the API has been down a while) the oldest are dropped.</summary>
        public int MaxQueued { get; set; } = 500;

        /// <summary>How often queued entries are sent, in seconds.</summary>
        public int SendEverySeconds { get; set; } = 10;

        /// <summary>
        /// How long an entry is held waiting for the API (and its database) to
        /// accept it before it is written to the Windows Event Log instead, in minutes.
        /// </summary>
        public int HoldForMinutes { get; set; } = 5;

        public int EffectiveMaxQueued => Math.Clamp(MaxQueued, 10, 10000);
        public TimeSpan EffectiveSendEvery => TimeSpan.FromSeconds(Math.Clamp(SendEverySeconds, 1, 3600));
        public TimeSpan EffectiveHoldFor => TimeSpan.FromMinutes(Math.Clamp(HoldForMinutes, 0, 1440));

        public LogLevel EffectiveMinimumLevel =>
            Enum.TryParse<LogLevel>(MinimumLevel, ignoreCase: true, out var level) && level >= LogLevel.Warning && level <= LogLevel.Critical
                ? level
                : LogLevel.Warning;
    }
}
