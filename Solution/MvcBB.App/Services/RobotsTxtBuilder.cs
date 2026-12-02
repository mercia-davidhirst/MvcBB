using System.Text;

namespace MvcBB.App.Services
{
    /// <summary>
    /// Writes /robots.txt: the named search engines may crawl the public
    /// pages but not the areas behind sign-in, every other crawler is turned
    /// away, and the sitemap is announced. robots.txt is only a request;
    /// SecurityHeadersMiddleware also marks those areas noindex.
    /// </summary>
    public static class RobotsTxtBuilder
    {
        public static string Build(SeoOptions options, string baseUrl)
        {
            var text = new StringBuilder();
            text.Append("# robots.txt - the major search engines may index the public forum;\n");
            text.Append("# everything behind sign-in is off limits, and all other crawlers are turned away.\n\n");

            var bots = CleanBots(options.AllowedBots);
            if (bots.Count > 0)
            {
                foreach (var bot in bots)
                {
                    text.Append("User-agent: ").Append(bot).Append('\n');
                }

                // Matching is case sensitive, and the links the site writes
                // are in PascalCase, but the routes answer to any case.
                var seen = new HashSet<string>(StringComparer.Ordinal);
                foreach (var path in SeoPaths.All(options))
                {
                    foreach (var variant in new[] { path, path.ToLowerInvariant() })
                    {
                        if (seen.Add(variant))
                        {
                            text.Append("Disallow: ").Append(variant).Append('\n');
                        }
                    }
                }

                text.Append('\n');
            }

            text.Append("User-agent: *\n");
            text.Append("Disallow: /\n\n");
            text.Append("Sitemap: ").Append(baseUrl).Append("/sitemap.xml\n");
            return text.ToString();
        }

        /// <summary>Only letters, digits, dot, dash and underscore: a crawler token, never a line break or a second directive.</summary>
        public static IReadOnlyList<string> CleanBots(IEnumerable<string>? configured)
        {
            var source = configured?.Any(b => !string.IsNullOrWhiteSpace(b)) == true
                ? configured
                : SeoOptions.DefaultAllowedBots;

            return source
                .Select(b => b?.Trim() ?? string.Empty)
                .Where(b => b.Length > 0 && b != "*" && b.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_'))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
    }
}
