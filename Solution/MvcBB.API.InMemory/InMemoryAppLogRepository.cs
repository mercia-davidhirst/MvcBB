using MvcBB.Shared.Interfaces;
using MvcBB.Shared.Models.Logging;

namespace MvcBB.API.InMemory
{
    public class InMemoryAppLogRepository : IAppLogRepository
    {
        private readonly InMemoryStore _store;
        private readonly object _lock = new();
        private long _nextId = 1;

        public InMemoryAppLogRepository(InMemoryStore store)
        {
            _store = store;
        }

        public void Add(AppLogEntry entry)
        {
            lock (_lock)
            {
                entry.Id = _nextId++;
                _store.AppLogs.Add(entry);
            }
        }

        public AppLogPage GetPage(string? level, int page, int pageSize)
        {
            page = Math.Max(1, page);
            pageSize = Math.Max(1, pageSize);
            lock (_lock)
            {
                var matching = _store.AppLogs
                    .Where(e => string.IsNullOrEmpty(level) || string.Equals(e.Level, level, StringComparison.OrdinalIgnoreCase))
                    .OrderByDescending(e => e.CreatedAt)
                    .ThenByDescending(e => e.Id)
                    .ToList();
                return new AppLogPage
                {
                    Items = matching.Skip((page - 1) * pageSize).Take(pageSize).ToList(),
                    Total = matching.Count,
                    Page = page,
                    PageSize = pageSize
                };
            }
        }

        public int Clear()
        {
            lock (_lock)
            {
                var count = _store.AppLogs.Count;
                _store.AppLogs.Clear();
                return count;
            }
        }

        public int Prune(DateTime olderThan)
        {
            lock (_lock)
            {
                return _store.AppLogs.RemoveAll(e => e.CreatedAt < olderThan);
            }
        }
    }
}
