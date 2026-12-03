namespace MvcBB.App.Services
{
    /// <summary>The "Seo" section of the App's configuration: sitemap.xml and robots.txt.</summary>
    public sealed class SeoOptions
    {
        public const string SectionName = "Seo";

        public const int MinSitemapPageSize = 100;
        public const int MaxSitemapPageSize = 50_000;

        /// <summary>The search engines robots.txt lets in when AllowedBots isn't configured.</summary>
        public static readonly string[] DefaultAllowedBots =
        {
            "Googlebot", "Google-InspectionTool", "Bingbot", "Applebot", "DuckDuckBot",
            "Slurp", "YandexBot", "Baiduspider", "Qwantify"
        };

        /// <summary>Off, the App serves neither /robots.txt nor the sitemaps.</summary>
        public bool Enabled { get; set; } = true;

        /// <summary>
        /// The site's public address (https://forum.example.com, plus a
        /// folder if it lives in one). Empty works it out from each request.
        /// </summary>
        public string? PublicBaseUrl { get; set; }

        /// <summary>How many threads each thread sitemap lists (rounded to whole hundreds, 100 to 50000).</summary>
        public int SitemapPageSize { get; set; } = 5_000;

        /// <summary>How long the board and thread lists behind the sitemaps are reused.</summary>
        public int SitemapCacheMinutes { get; set; } = 60;

        /// <summary>User agents robots.txt lets crawl the public pages. Every other crawler is disallowed.</summary>
        public List<string>? AllowedBots { get; set; }

        /// <summary>Extra paths (such as a mod's) to disallow and mark noindex, on top of the built-in private areas.</summary>
        public List<string>? ExtraDisallowPaths { get; set; }

        public int EffectivePageSize =>
            Math.Clamp(SitemapPageSize / 100 * 100, MinSitemapPageSize, MaxSitemapPageSize);

        public TimeSpan EffectiveCacheDuration =>
            TimeSpan.FromMinutes(Math.Clamp(SitemapCacheMinutes, 1, 24 * 60));
    }

    /// <summary>Which parts of the site are kept out of search engines.</summary>
    public static class SeoPaths
    {
        /// <summary>
        /// Everything behind sign-in (or only useful when signed in), plus
        /// search results. A prefix covers everything beneath it.
        /// </summary>
        public static readonly string[] PrivatePaths =
        {
            "/Admin",           // also AdminEmails
            "/Account",         // sign in, register, profile, password reset
            "/Messages",
            "/Notifications",
            "/Moderation",
            "/Reports",
            "/Traffic",
            "/Redirects",
            "/Mods",
            "/Search",
            "/api/",
            "/Boards/Create", "/Boards/Edit", "/Boards/Delete", "/Boards/GetRecentThreads",
            "/Threads/Create", "/Threads/CreatePost", "/Threads/Reply", "/Threads/QuotePost",
            "/Threads/LikePost", "/Threads/VotePoll", "/Threads/Watch", "/Threads/Unwatch",
            "/Threads/MarkRead", "/Threads/Edit", "/Threads/EditPost", "/Threads/Delete",
            "/Members/MentionSuggestions"
        };

        /// <summary>The built-in private paths plus the configured extras, tidied.</summary>
        public static IReadOnlyList<string> All(SeoOptions options)
        {
            var paths = new List<string>(PrivatePaths);
            foreach (var extra in options.ExtraDisallowPaths ?? new List<string>())
            {
                var path = extra?.Trim();
                if (string.IsNullOrEmpty(path) || path.Any(c => char.IsControl(c) || char.IsWhiteSpace(c)))
                {
                    continue;
                }

                paths.Add(path.StartsWith('/') ? path : "/" + path);
            }

            return paths;
        }

        /// <summary>True when the request path is under one of the private paths (any letter case).</summary>
        public static bool IsPrivate(PathString requestPath, IReadOnlyList<string> privatePaths)
        {
            var value = requestPath.Value;
            if (string.IsNullOrEmpty(value))
            {
                return false;
            }

            foreach (var prefix in privatePaths)
            {
                if (!value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                // "/Admin" covers "/Admin" and "/Admin/Users", and the
                // AdminEmails controller too, but a prefix naming a whole
                // action ("/Threads/Edit") must not swallow "/Threads/Editorial".
                if (prefix.EndsWith('/') || value.Length == prefix.Length
                    || value[prefix.Length] == '/' || value[prefix.Length] == '.'
                    || prefix is "/Admin")
                {
                    return true;
                }
            }

            return false;
        }
    }
}
