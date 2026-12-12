using MvcBB.Shared.Models.Logging;

namespace MvcBB.Shared.Interfaces
{
    /// <summary>Where the App's reported warnings and errors are kept (the AppLogs table).</summary>
    public interface IAppLogRepository
    {
        void Add(AppLogEntry entry);

        /// <summary>
        /// One page of entries, newest first. <paramref name="level"/> limits it
        /// to one level (Warning, Error or Critical); null or empty means all.
        /// </summary>
        AppLogPage GetPage(string? level, int page, int pageSize);

        /// <summary>Deletes every entry. Returns how many went.</summary>
        int Clear();

        /// <summary>Deletes entries older than the cutoff (UTC). Returns how many went.</summary>
        int Prune(DateTime olderThan);
    }
}
