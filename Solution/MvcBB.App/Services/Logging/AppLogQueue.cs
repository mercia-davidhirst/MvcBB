using MvcBB.Shared.Models.Logging;

namespace MvcBB.App.Services.Logging
{
    /// <summary>
    /// Warnings and errors waiting to be sent to the API. Logging never waits on
    /// the network: an entry is added here in memory and AppLogFlusher sends it
    /// when the API answers. Startup warnings, logged before the API is
    /// reachable, simply wait here. The queue is bounded - when it is full the
    /// oldest entry is dropped (and counted) so a long outage can't use up memory.
    /// </summary>
    public sealed class AppLogQueue
    {
        private readonly object _gate = new();
        private readonly List<AppLogEntry> _entries = new();
        private readonly int _capacity;

        public AppLogQueue(int capacity = 500)
        {
            _capacity = Math.Max(1, capacity);
        }

        /// <summary>How many entries were dropped because the queue was full.</summary>
        public long Dropped { get; private set; }

        public int Count
        {
            get { lock (_gate) { return _entries.Count; } }
        }

        public void Enqueue(AppLogEntry entry)
        {
            lock (_gate)
            {
                if (_entries.Count >= _capacity)
                {
                    _entries.RemoveAt(0);
                    Dropped++;
                }

                _entries.Add(entry);
            }
        }

        /// <summary>Up to <paramref name="max"/> of the oldest entries, left in the queue.</summary>
        public IReadOnlyList<AppLogEntry> Peek(int max)
        {
            lock (_gate)
            {
                return _entries.Take(Math.Max(0, max)).ToList();
            }
        }

        /// <summary>Takes out entries previously returned by <see cref="Peek"/> (those still queued).</summary>
        public void Remove(IEnumerable<AppLogEntry> entries)
        {
            var set = new HashSet<AppLogEntry>(entries);
            lock (_gate)
            {
                _entries.RemoveAll(set.Contains);
            }
        }
    }
}
