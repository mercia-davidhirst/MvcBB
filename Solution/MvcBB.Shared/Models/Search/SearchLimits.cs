using System.Globalization;

namespace MvcBB.Shared.Models.Search
{
    /// <summary>
    /// The limits that keep a search from tying up the server: how many pages
    /// of results can be asked for, and how long the database may spend on
    /// one query. Read from the API's "Search" configuration section.
    /// </summary>
    public sealed class SearchLimits
    {
        public const string SectionName = "Search";

        public const int DefaultMaxPage = 50;
        public const int MaxPageCeiling = 10_000;
        public const int DefaultTimeoutSeconds = 10;
        public const int TimeoutSecondsCeiling = 600;

        public static SearchLimits Default { get; } = new();

        /// <summary>The last results page that can be requested (1 to 10000, default 50).</summary>
        public int MaxPage { get; init; } = DefaultMaxPage;

        /// <summary>How long one search query may run before it's abandoned (1 to 600 seconds, default 10).</summary>
        public int TimeoutSeconds { get; init; } = DefaultTimeoutSeconds;

        /// <summary>Builds the limits from the raw configuration values, ignoring anything missing or not a number and clamping the rest.</summary>
        public static SearchLimits From(string? maxPage, string? timeoutSeconds) => new()
        {
            MaxPage = Parse(maxPage, DefaultMaxPage, 1, MaxPageCeiling),
            TimeoutSeconds = Parse(timeoutSeconds, DefaultTimeoutSeconds, 1, TimeoutSecondsCeiling)
        };

        private static int Parse(string? value, int fallback, int min, int max) =>
            int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n)
                ? Math.Clamp(n, min, max)
                : fallback;
    }

    /// <summary>Thrown by a repository when a search query ran past the configured timeout.</summary>
    public sealed class SearchTimeoutException : Exception
    {
        public SearchTimeoutException(Exception? inner = null)
            : base("The search took too long.", inner)
        {
        }
    }
}
