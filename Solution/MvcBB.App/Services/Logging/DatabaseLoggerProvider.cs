using Microsoft.Extensions.Options;
using MvcBB.Shared.Models.Logging;

namespace MvcBB.App.Services.Logging
{
    /// <summary>
    /// Passes the App's own warnings and errors (from every part of it, and from
    /// ASP.NET Core) to <see cref="AppLogQueue"/>, to be kept in the database.
    /// It sits beside the usual console and debug logging, which carry on as before.
    /// </summary>
    public sealed class DatabaseLoggerProvider : ILoggerProvider
    {
        // The logging of the logging, and of the HTTP calls it makes: a failed
        // send would otherwise be logged, queued and sent again, for ever.
        private static readonly string[] ExcludedCategories =
        {
            "MvcBB.App.Services.Logging",
            "System.Net.Http.HttpClient",
        };

        private readonly AppLogQueue _queue;
        private readonly TimeProvider _time;
        private readonly LogLevel _minimum;

        public DatabaseLoggerProvider(AppLogQueue queue, AppLogOptions options, TimeProvider time)
        {
            _queue = queue;
            _time = time;
            _minimum = options.EffectiveMinimumLevel;
        }

        public ILogger CreateLogger(string categoryName) => new DatabaseLogger(categoryName, _queue, _time, _minimum, IsExcluded(categoryName));

        public void Dispose()
        {
        }

        public static bool IsExcluded(string category) =>
            ExcludedCategories.Any(prefix => category.StartsWith(prefix, StringComparison.Ordinal));

        public static string LevelName(LogLevel level) => level switch
        {
            LogLevel.Warning => AppLogEntry.Warning,
            LogLevel.Critical => AppLogEntry.Critical,
            _ => AppLogEntry.Error
        };

        private sealed class DatabaseLogger : ILogger
        {
            private readonly string _category;
            private readonly AppLogQueue _queue;
            private readonly TimeProvider _time;
            private readonly LogLevel _minimum;
            private readonly bool _excluded;

            public DatabaseLogger(string category, AppLogQueue queue, TimeProvider time, LogLevel minimum, bool excluded)
            {
                _category = category;
                _queue = queue;
                _time = time;
                _minimum = minimum;
                _excluded = excluded;
            }

            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) =>
                !_excluded && logLevel != LogLevel.None && logLevel >= _minimum;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                if (!IsEnabled(logLevel))
                {
                    return;
                }

                try
                {
                    var message = formatter(state, exception);
                    if (string.IsNullOrWhiteSpace(message))
                    {
                        message = exception?.Message ?? string.Empty;
                    }

                    _queue.Enqueue(new AppLogEntry
                    {
                        CreatedAt = _time.GetUtcNow().UtcDateTime,
                        Level = LevelName(logLevel),
                        Source = "App",
                        Category = _category,
                        Message = message,
                        Exception = exception?.ToString()
                    });
                }
                catch
                {
                    // Logging must never be the thing that breaks a request.
                }
            }
        }
    }
}
