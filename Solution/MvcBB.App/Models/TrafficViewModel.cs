using MvcBB.App.Services;

namespace MvcBB.App.Models
{
    /// <summary>What the admin Traffic page is showing, as given in its address.</summary>
    public sealed class TrafficFilter
    {
        public const string RequestsView = "requests";
        public const string VisitorsView = "visitors";

        /// <summary><see cref="RequestsView"/> (default) or <see cref="VisitorsView"/>.</summary>
        public string? View { get; set; }

        /// <summary>Only members, guests or bots.</summary>
        public OnlineVisitorKind? Kind { get; set; }

        /// <summary>Only this status class: 2 for 2xx ... 5 for 5xx.</summary>
        public int? Status { get; set; }

        /// <summary>Only the last this-many minutes.</summary>
        public int? Minutes { get; set; }

        /// <summary>Text to find in the IP address, path, referrer, user agent or name.</summary>
        public string? Search { get; set; }

        /// <summary>Only one visitor - see <see cref="VisitorIdentity.Key"/>.</summary>
        public string? Visitor { get; set; }

        /// <summary>Visitors view order: "requests" for busiest first, otherwise most recent first.</summary>
        public string? Sort { get; set; }

        public int Page { get; set; } = 1;

        public bool IsVisitorsView => string.Equals(View, VisitorsView, StringComparison.OrdinalIgnoreCase);

        public bool SortByRequests => string.Equals(Sort, "requests", StringComparison.OrdinalIgnoreCase);

        public bool IsFiltered =>
            Kind != null || Status != null || Minutes != null
            || !string.IsNullOrWhiteSpace(Search) || !string.IsNullOrEmpty(Visitor);

        /// <summary>
        /// Route values for a link that keeps this filter, with any of them
        /// changed (null removes one). The page goes back to 1 unless given.
        /// </summary>
        public Dictionary<string, string> RouteValues(params (string Name, object? Value)[] changes)
        {
            var values = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
            {
                ["view"] = IsVisitorsView ? VisitorsView : null,
                ["kind"] = Kind,
                ["status"] = Status,
                ["minutes"] = Minutes,
                ["search"] = string.IsNullOrWhiteSpace(Search) ? null : Search,
                ["visitor"] = string.IsNullOrEmpty(Visitor) ? null : Visitor,
                ["sort"] = SortByRequests ? "requests" : null
            };

            foreach (var (name, value) in changes)
            {
                values[name] = value;
            }

            return values
                .Where(v => v.Value != null)
                .ToDictionary(v => v.Key, v => v.Value!.ToString()!);
        }
    }

    /// <summary>One visitor's requests, rolled up.</summary>
    public sealed class TrafficVisitor
    {
        /// <summary>The visitor's latest request.</summary>
        public required TrafficEntry Latest { get; init; }

        public required int Requests { get; init; }

        /// <summary>Requests answered with a 4xx or 5xx status.</summary>
        public required int Errors { get; init; }

        public required int IpAddresses { get; init; }
        public required DateTime FirstSeenUtc { get; init; }

        /// <summary>Whether the "Who's online" card is counting this visitor now.</summary>
        public required bool Online { get; init; }

        public DateTime LastSeenUtc => Latest.TimeUtc;
    }

    public sealed class TrafficCount
    {
        public required string Value { get; init; }
        public required int Requests { get; init; }
    }

    public sealed class TrafficViewModel
    {
        public const int PageSize = 50;

        public required TrafficFilter Filter { get; init; }

        public bool Enabled { get; init; }
        public int MaxEntries { get; init; }
        public int RetentionHours { get; init; }

        /// <summary>Requests held, before filtering.</summary>
        public int HeldRequests { get; init; }

        public DateTime? OldestUtc { get; init; }

        /// <summary>What the home page "Who's online" card is counting now.</summary>
        public required OnlineVisitorsSnapshot Online { get; init; }

        // Everything below is for the requests matching the filter.

        public int Requests { get; init; }
        public int MemberRequests { get; init; }
        public int GuestRequests { get; init; }
        public int BotRequests { get; init; }
        public int Members { get; init; }
        public int Guests { get; init; }
        public int Bots { get; init; }

        /// <summary>Guests with just one request among those shown: often a script posing as a browser.</summary>
        public int SingleRequestGuests { get; init; }

        /// <summary>Requests by status class, index 2 for 2xx and so on.</summary>
        public int[] StatusClasses { get; init; } = new int[6];

        public IReadOnlyList<TrafficCount> TopPaths { get; init; } = Array.Empty<TrafficCount>();
        public IReadOnlyList<TrafficCount> TopIpAddresses { get; init; } = Array.Empty<TrafficCount>();
        public IReadOnlyList<TrafficCount> TopUserAgents { get; init; } = Array.Empty<TrafficCount>();

        /// <summary>This page of the requests view; empty in the visitors view.</summary>
        public IReadOnlyList<TrafficEntry> PageRequests { get; init; } = Array.Empty<TrafficEntry>();

        /// <summary>This page of the visitors view; empty in the requests view.</summary>
        public IReadOnlyList<TrafficVisitor> PageVisitors { get; init; } = Array.Empty<TrafficVisitor>();

        public int Page { get; init; } = 1;
        public int TotalPages { get; init; } = 1;
        public int Visitors => Members + Guests + Bots;
    }
}
