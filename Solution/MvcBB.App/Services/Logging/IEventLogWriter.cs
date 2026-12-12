using System.Diagnostics;
using MvcBB.Shared.Models.Logging;

namespace MvcBB.App.Services.Logging
{
    /// <summary>
    /// The last resort for an entry that couldn't be sent to the API (or that the
    /// API couldn't store): the Windows Event Log, which anyone with access to
    /// the server can read in Event Viewer (Windows Logs &gt; Application).
    /// </summary>
    public interface IEventLogWriter
    {
        /// <summary>Returns false when it couldn't be written (not Windows, or no permission).</summary>
        bool Write(AppLogEntry entry);
    }

    public sealed class WindowsEventLogWriter : IEventLogWriter
    {
        public const string SourceName = "MvcBB";
        public const int EventId = 1000;

        // Event Log entries are limited to a little over 31,000 characters.
        private const int MaxLength = 30000;

        // Creating our own source needs administrator rights, which a hosting
        // account rarely has. Failing that, a source every machine with .NET
        // already has is used, so the entry still lands in the Application log.
        private static readonly string[] FallbackSources = { ".NET Runtime" };

        private readonly object _gate = new();
        private string? _source;
        private bool _unavailable;

        public bool Write(AppLogEntry entry)
        {
            if (!OperatingSystem.IsWindows())
            {
                return false;
            }

            lock (_gate)
            {
                if (_unavailable)
                {
                    return false;
                }

                try
                {
                    _source ??= ChooseSource();
                    if (_source == null)
                    {
                        _unavailable = true;
                        return false;
                    }

                    var type = entry.Level == AppLogEntry.Warning ? EventLogEntryType.Warning : EventLogEntryType.Error;
                    EventLog.WriteEntry(_source, Format(entry), type, EventId);
                    return true;
                }
                catch
                {
                    // No permission to write there either - nothing more can be done.
                    _unavailable = true;
                    return false;
                }
            }
        }

        public static string Format(AppLogEntry entry)
        {
            var text = $"MvcBB {entry.Source} {entry.Level} at {entry.CreatedAt:yyyy-MM-dd HH:mm:ss} UTC"
                + (string.IsNullOrEmpty(entry.Category) ? string.Empty : $" [{entry.Category}]")
                + Environment.NewLine + entry.Message
                + (string.IsNullOrEmpty(entry.Exception) ? string.Empty : Environment.NewLine + entry.Exception);
            return text.Length <= MaxLength ? text : text.Substring(0, MaxLength);
        }

        [System.Runtime.Versioning.SupportedOSPlatform("windows")]
        private static string? ChooseSource()
        {
            try
            {
                if (EventLog.SourceExists(SourceName) || TryCreateSource())
                {
                    return SourceName;
                }
            }
            catch
            {
                // Not allowed to look (or to create): use the fallback.
            }

            foreach (var source in FallbackSources)
            {
                try
                {
                    if (EventLog.SourceExists(source))
                    {
                        return source;
                    }
                }
                catch
                {
                }
            }

            return null;
        }

        [System.Runtime.Versioning.SupportedOSPlatform("windows")]
        private static bool TryCreateSource()
        {
            try
            {
                EventLog.CreateEventSource(SourceName, "Application");
                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}
