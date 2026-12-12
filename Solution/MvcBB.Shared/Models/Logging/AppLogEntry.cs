namespace MvcBB.Shared.Models.Logging
{
    /// <summary>
    /// One warning or error the App reported, kept in the database so an admin
    /// can read it on Admin &gt; Logs without needing access to the server's
    /// console output or files. Added in v1.6.0.
    /// </summary>
    public class AppLogEntry
    {
        public const string Warning = "Warning";
        public const string Error = "Error";
        public const string Critical = "Critical";

        /// <summary>The levels that are kept; anything else a caller sends is stored as Error.</summary>
        public static readonly IReadOnlyList<string> Levels = new[] { Warning, Error, Critical };

        public const int MaxLevelLength = 16;
        public const int MaxSourceLength = 50;
        public const int MaxCategoryLength = 200;
        public const int MaxMessageLength = 4000;
        public const int MaxExceptionLength = 16000;

        public long Id { get; set; }

        /// <summary>When it happened, in UTC.</summary>
        public DateTime CreatedAt { get; set; }

        /// <summary>Warning, Error or Critical.</summary>
        public string Level { get; set; } = Error;

        /// <summary>Which part of the site reported it (always "App" for now).</summary>
        public string Source { get; set; } = "App";

        /// <summary>The logger category, usually the name of the class that logged it.</summary>
        public string? Category { get; set; }

        public string Message { get; set; } = string.Empty;

        /// <summary>The exception, with its stack trace, if there was one.</summary>
        public string? Exception { get; set; }

        /// <summary>
        /// Brings an entry from outside (the App's request body) into the shape
        /// the table holds: a known level, text no longer than its column, and a
        /// time that is UTC and not in the future. Returns the same instance.
        /// </summary>
        public AppLogEntry Normalize(DateTime nowUtc)
        {
            Id = 0;
            Level = Levels.FirstOrDefault(l => string.Equals(l, Level, StringComparison.OrdinalIgnoreCase)) ?? Error;
            Source = Clip(string.IsNullOrWhiteSpace(Source) ? "App" : Source.Trim(), MaxSourceLength)!;
            Category = Clip(Category, MaxCategoryLength);
            Message = Clip(Message ?? string.Empty, MaxMessageLength)!;
            Exception = string.IsNullOrWhiteSpace(Exception) ? null : Clip(Exception, MaxExceptionLength);

            var created = CreatedAt.Kind == DateTimeKind.Local ? CreatedAt.ToUniversalTime() : DateTime.SpecifyKind(CreatedAt, DateTimeKind.Utc);
            CreatedAt = created == default || created > nowUtc ? nowUtc : created;
            return this;
        }

        private static string? Clip(string? value, int max) =>
            value == null || value.Length <= max ? value : value.Substring(0, max);
    }

    /// <summary>One page of the log, newest first.</summary>
    public class AppLogPage
    {
        public List<AppLogEntry> Items { get; set; } = new();
        public int Total { get; set; }
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 50;
        public int TotalPages => PageSize <= 0 ? 0 : (int)Math.Ceiling(Total / (double)PageSize);
    }
}
