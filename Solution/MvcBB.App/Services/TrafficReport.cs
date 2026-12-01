using MvcBB.App.Models;

namespace MvcBB.App.Services
{
    /// <summary>Filters, counts and pages the logged requests for the admin Traffic page.</summary>
    public static class TrafficReport
    {
        private const int TopCount = 10;

        public static TrafficViewModel Build(TrafficLog log, OnlineVisitorTracker tracker,
            TrafficFilter filter, int onlineWindowMinutes, DateTime nowUtc)
        {
            var held = log.GetEntries(nowUtc);
            var matches = Filter(held, filter, nowUtc);
            var online = tracker.GetSnapshot(onlineWindowMinutes, nowUtc);

            // Entries are newest first, so each group's first is its latest.
            var visitors = matches
                .GroupBy(e => e.VisitorKey, StringComparer.Ordinal)
                .Select(g => new TrafficVisitor
                {
                    Latest = g.First(),
                    Requests = g.Count(),
                    Errors = g.Count(e => e.StatusCode >= 400),
                    IpAddresses = g.Select(e => e.IpAddress).Distinct().Count(),
                    FirstSeenUtc = g.Min(e => e.TimeUtc),
                    Online = tracker.IsOnline(g.Key, online.WindowMinutes, nowUtc)
                })
                .ToList();

            var total = filter.IsVisitorsView ? visitors.Count : matches.Count;
            var totalPages = Math.Max(1, (total + TrafficViewModel.PageSize - 1) / TrafficViewModel.PageSize);
            var page = Math.Clamp(filter.Page, 1, totalPages);
            var skip = (page - 1) * TrafficViewModel.PageSize;

            var statusClasses = new int[6];
            foreach (var entry in matches)
            {
                var statusClass = entry.StatusCode / 100;
                if (statusClass >= 1 && statusClass <= 5)
                {
                    statusClasses[statusClass]++;
                }
            }

            var orderedVisitors = filter.SortByRequests
                ? visitors.OrderByDescending(v => v.Requests).ThenByDescending(v => v.LastSeenUtc)
                : visitors.OrderByDescending(v => v.LastSeenUtc);

            return new TrafficViewModel
            {
                Filter = filter,
                Enabled = log.Enabled,
                MaxEntries = log.MaxEntries,
                RetentionHours = (int)log.Retention.TotalHours,
                HeldRequests = held.Count,
                OldestUtc = held.Count > 0 ? held[^1].TimeUtc : null,
                Online = online,
                Requests = matches.Count,
                MemberRequests = matches.Count(e => e.Kind == OnlineVisitorKind.Member),
                GuestRequests = matches.Count(e => e.Kind == OnlineVisitorKind.Guest),
                BotRequests = matches.Count(e => e.Kind == OnlineVisitorKind.Bot),
                Members = visitors.Count(v => v.Latest.Kind == OnlineVisitorKind.Member),
                Guests = visitors.Count(v => v.Latest.Kind == OnlineVisitorKind.Guest),
                Bots = visitors.Count(v => v.Latest.Kind == OnlineVisitorKind.Bot),
                SingleRequestGuests = visitors.Count(v => v.Latest.Kind == OnlineVisitorKind.Guest && v.Requests == 1),
                StatusClasses = statusClasses,
                TopPaths = Top(matches, e => e.Path),
                TopIpAddresses = Top(matches, e => e.IpAddress),
                TopUserAgents = Top(matches, e => e.UserAgent),
                PageRequests = filter.IsVisitorsView
                    ? Array.Empty<TrafficEntry>()
                    : matches.Skip(skip).Take(TrafficViewModel.PageSize).ToList(),
                PageVisitors = filter.IsVisitorsView
                    ? orderedVisitors.Skip(skip).Take(TrafficViewModel.PageSize).ToList()
                    : Array.Empty<TrafficVisitor>(),
                Page = page,
                TotalPages = totalPages
            };
        }

        private static List<TrafficEntry> Filter(IReadOnlyList<TrafficEntry> entries, TrafficFilter filter, DateTime nowUtc)
        {
            IEnumerable<TrafficEntry> result = entries;

            if (filter.Kind is { } kind)
            {
                result = result.Where(e => e.Kind == kind);
            }

            if (filter.Status is { } status)
            {
                result = result.Where(e => e.StatusCode / 100 == status);
            }

            if (filter.Minutes is > 0 and var minutes)
            {
                var since = nowUtc.AddMinutes(-Math.Min(minutes, TrafficLogOptions.MaxRetentionHours * 60));
                result = result.Where(e => e.TimeUtc >= since);
            }

            if (!string.IsNullOrEmpty(filter.Visitor))
            {
                result = result.Where(e => string.Equals(e.VisitorKey, filter.Visitor, StringComparison.Ordinal));
            }

            var search = filter.Search?.Trim();
            if (!string.IsNullOrEmpty(search))
            {
                bool Has(string? value) => value?.Contains(search, StringComparison.OrdinalIgnoreCase) == true;
                result = result.Where(e => Has(e.IpAddress) || Has(e.Path) || Has(e.UserAgent) || Has(e.Referrer) || Has(e.Name));
            }

            return result.ToList();
        }

        private static List<TrafficCount> Top(List<TrafficEntry> entries, Func<TrafficEntry, string> value) =>
            entries
                .GroupBy(value, StringComparer.Ordinal)
                .Select(g => new TrafficCount { Value = g.Key, Requests = g.Count() })
                .OrderByDescending(c => c.Requests)
                .ThenBy(c => c.Value, StringComparer.Ordinal)
                .Take(TopCount)
                .ToList();
    }
}
