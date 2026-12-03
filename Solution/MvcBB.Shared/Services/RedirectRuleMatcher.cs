using System.Text;
using System.Text.RegularExpressions;
using MvcBB.Shared.Models.Redirect;

namespace MvcBB.Shared.Services
{
    /// <summary>A request that a rule applies to, and where to send it. The location is a path on this site (no PathBase).</summary>
    public sealed record RedirectMatch(RedirectRuleModel Rule, string Location);

    /// <summary>One piece of a source or target: literal text, or a {name} / {name:int} placeholder.</summary>
    internal readonly record struct RedirectToken(string? Literal, string? Name, bool IsInt);

    /// <summary>
    /// The text rules of a redirect's source and target: how placeholders are
    /// written, what a safe target is, and the paths redirects never apply to.
    /// </summary>
    public static class RedirectRuleText
    {
        public const int MaxLength = 500;

        /// <summary>
        /// Paths redirects never apply to, so a mistaken rule can't lock the
        /// admins out of the page that edits the rules, or out of signing in.
        /// </summary>
        public static readonly IReadOnlyList<string> ReservedPrefixes = new[] { "/Admin", "/Redirects", "/Account/Login" };

        private static readonly Regex PlaceholderRegex = new(@"\{([^{}]*)\}", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
        private static readonly Regex NameRegex = new(@"^[A-Za-z][A-Za-z0-9_]{0,31}$", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
        private static readonly Regex SchemeRegex = new(@"^[A-Za-z][A-Za-z0-9+.\-]*:", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

        /// <summary>Trims, and adds the leading slash an address typed without one needs ("Threads/1" is "/Threads/1").</summary>
        public static string Normalize(string? value)
        {
            var text = (value ?? string.Empty).Trim();
            return text.Length == 0 || text[0] == '/' ? text : "/" + text;
        }

        /// <summary>True for a request path redirects must leave alone.</summary>
        public static bool IsReservedPath(string? path) => ReservedPrefixes.Any(prefix => StartsWithSegments(path, prefix));

        internal static bool StartsWithSegments(string? path, string prefix)
        {
            if (path == null || !path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            return path.Length == prefix.Length || path[prefix.Length] is '/' or '?';
        }

        /// <summary>
        /// Checks an address is one this site could safely redirect to: a path
        /// on this site, never another site. Returns the problem, or null.
        /// Run it on the address as typed (trimmed), before <see cref="Normalize"/>.
        /// </summary>
        public static string? CheckLocalPath(string raw)
        {
            if (raw.Contains('\\'))
            {
                return "must not contain a backslash.";
            }

            // Browsers drop tabs and line breaks from an address, so "/<tab>/host" would become "//host".
            if (raw.Any(c => char.IsWhiteSpace(c) || char.IsControl(c)))
            {
                return "must not contain spaces or control characters.";
            }

            if (raw.StartsWith("//", StringComparison.Ordinal))
            {
                return "must be a path on this site, so it can't start with //.";
            }

            if (SchemeRegex.IsMatch(raw))
            {
                return "must be a path on this site, not a full web address.";
            }

            return null;
        }

        /// <summary>The same check for a finished redirect location, as a last line of defence.</summary>
        public static bool IsSafeLocation(string? location) =>
            !string.IsNullOrEmpty(location)
            && location[0] == '/'
            && (location.Length == 1 || (location[1] != '/' && location[1] != '\\'))
            && !location.Any(c => char.IsControl(c) || char.IsWhiteSpace(c) || c == '\\');

        /// <summary>Splits text into literals and placeholders. False, with the problem, when a brace is unmatched or a name is wrong.</summary>
        internal static bool TryTokenize(string text, bool allowConstraint, out List<RedirectToken> tokens, out string? error)
        {
            tokens = new List<RedirectToken>();
            error = null;
            var position = 0;

            foreach (Match match in PlaceholderRegex.Matches(text))
            {
                if (!AddLiteral(text.Substring(position, match.Index - position), tokens))
                {
                    error = "has a { or } that isn't part of a {name} placeholder.";
                    return false;
                }

                var body = match.Groups[1].Value;
                var isInt = false;
                if (allowConstraint && body.EndsWith(":int", StringComparison.Ordinal))
                {
                    isInt = true;
                    body = body[..^4];
                }

                if (!NameRegex.IsMatch(body))
                {
                    error = $"has the placeholder {{{match.Groups[1].Value}}}, whose name must be letters, digits or underscores starting with a letter" +
                            (allowConstraint ? " (optionally followed by :int)." : ".");
                    return false;
                }

                tokens.Add(new RedirectToken(null, body, isInt));
                position = match.Index + match.Length;
            }

            if (!AddLiteral(text[position..], tokens))
            {
                error = "has a { or } that isn't part of a {name} placeholder.";
                return false;
            }

            return true;
        }

        private static bool AddLiteral(string literal, List<RedirectToken> tokens)
        {
            if (literal.Contains('{') || literal.Contains('}'))
            {
                return false;
            }

            if (literal.Length > 0)
            {
                tokens.Add(new RedirectToken(literal, null, false));
            }

            return true;
        }

        /// <summary>Splits an address into its path and its query string (without the "?").</summary>
        internal static (string Path, string Query) Split(string address)
        {
            var mark = address.IndexOf('?');
            return mark < 0 ? (address, string.Empty) : (address[..mark], address[(mark + 1)..]);
        }

        /// <summary>Reads a raw query string into decoded name/value pairs.</summary>
        public static IReadOnlyList<KeyValuePair<string, string>> ParseQuery(string? rawQuery)
        {
            var pairs = new List<KeyValuePair<string, string>>();
            var query = (rawQuery ?? string.Empty).TrimStart('?');
            if (query.Length == 0)
            {
                return pairs;
            }

            foreach (var part in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
            {
                var equals = part.IndexOf('=');
                var name = equals < 0 ? part : part[..equals];
                var value = equals < 0 ? string.Empty : part[(equals + 1)..];
                pairs.Add(new KeyValuePair<string, string>(Decode(name), Decode(value)));
            }

            return pairs;
        }

        private static string Decode(string text)
        {
            try
            {
                return Uri.UnescapeDataString(text.Replace('+', ' '));
            }
            catch (UriFormatException)
            {
                return text;
            }
        }
    }

    /// <summary>
    /// A rule compiled for matching. Source placeholders become regex groups:
    /// {name} matches one path segment (or one query value), {name:int} only
    /// digits. Matching ignores case and a trailing slash, and the request may
    /// carry extra query parameters the source doesn't mention.
    /// </summary>
    internal sealed class CompiledRedirectRule
    {
        private static readonly TimeSpan MatchTimeout = TimeSpan.FromMilliseconds(100);
        private const int MaxPathLength = 2048;

        private readonly Regex _pathRegex;
        private readonly Dictionary<string, int> _pathGroups;
        private readonly List<QueryCondition> _query;
        private readonly List<RedirectToken> _target;

        public RedirectRuleModel Rule { get; }

        /// <summary>Rules with more query conditions, then more literal text, are tried first.</summary>
        public int Specificity { get; }

        private sealed record QueryCondition(string Name, Regex Value, Dictionary<string, int> Groups);

        private CompiledRedirectRule(
            RedirectRuleModel rule, Regex pathRegex, Dictionary<string, int> pathGroups,
            List<QueryCondition> query, List<RedirectToken> target, int specificity)
        {
            Rule = rule;
            _pathRegex = pathRegex;
            _pathGroups = pathGroups;
            _query = query;
            _target = target;
            Specificity = specificity;
        }

        /// <summary>Compiles a rule, or returns null (with why) when its source or target isn't valid.</summary>
        public static CompiledRedirectRule? TryCompile(RedirectRuleModel rule, out string? error)
        {
            error = null;
            var source = RedirectRuleText.Normalize(rule.Source);
            var targetText = RedirectRuleText.Normalize(rule.Target);
            var (path, query) = RedirectRuleText.Split(source);

            if (!RedirectRuleText.TryTokenize(path, true, out var pathTokens, out var pathError))
            {
                error = "The source " + pathError;
                return null;
            }

            if (!RedirectRuleText.TryTokenize(targetText, false, out var targetTokens, out var targetError))
            {
                error = "The target " + targetError;
                return null;
            }

            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var literalLength = 0;

            // Path: /thread.php, /forum/{boardId}/topics. A trailing slash is optional.
            var tokens = new List<RedirectToken>(pathTokens);
            if (tokens.Count > 0 && tokens[^1].Literal is { Length: > 1 } last && last.EndsWith('/'))
            {
                tokens[^1] = tokens[^1] with { Literal = last[..^1] };
            }

            var pattern = new StringBuilder("^");
            var pathGroups = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var groupNumber = 0;
            foreach (var token in tokens)
            {
                if (token.Literal != null)
                {
                    pattern.Append(Regex.Escape(token.Literal));
                    literalLength += token.Literal.Length;
                    continue;
                }

                if (!names.Add(token.Name!))
                {
                    error = $"The source uses the placeholder {{{token.Name}}} more than once.";
                    return null;
                }

                groupNumber++;
                pathGroups[token.Name!] = groupNumber;
                pattern.Append(token.IsInt ? "([0-9]{1,18})" : "([^/]+)");
            }

            // The root path "/" has no trailing slash to make optional.
            pattern.Append(tokens.Count == 1 && tokens[0].Literal == "/" ? "$" : "/?$");

            var conditions = new List<QueryCondition>();
            if (query.Length > 0)
            {
                foreach (var part in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
                {
                    var equals = part.IndexOf('=');
                    if (equals <= 0)
                    {
                        error = $"The source's query part \"{part}\" must be written name=value.";
                        return null;
                    }

                    var name = part[..equals];
                    if (name.Contains('{') || name.Contains('}'))
                    {
                        error = "The source's query parameter names can't contain placeholders.";
                        return null;
                    }

                    if (!RedirectRuleText.TryTokenize(part[(equals + 1)..], true, out var valueTokens, out var valueError))
                    {
                        error = "The source " + valueError;
                        return null;
                    }

                    var valuePattern = new StringBuilder("^");
                    var groups = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                    var number = 0;
                    foreach (var token in valueTokens)
                    {
                        if (token.Literal != null)
                        {
                            valuePattern.Append(Regex.Escape(token.Literal));
                            literalLength += token.Literal.Length;
                            continue;
                        }

                        if (!names.Add(token.Name!))
                        {
                            error = $"The source uses the placeholder {{{token.Name}}} more than once.";
                            return null;
                        }

                        number++;
                        groups[token.Name!] = number;
                        valuePattern.Append(token.IsInt ? "([0-9]{1,18})" : "(.+)");
                    }

                    valuePattern.Append('$');
                    conditions.Add(new QueryCondition(
                        name,
                        new Regex(valuePattern.ToString(), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, MatchTimeout),
                        groups));
                }
            }

            foreach (var token in targetTokens.Where(t => t.Name != null))
            {
                if (!names.Contains(token.Name!))
                {
                    error = $"The target uses {{{token.Name}}}, which the source doesn't define.";
                    return null;
                }
            }

            return new CompiledRedirectRule(
                rule,
                new Regex(pattern.ToString(), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, MatchTimeout),
                pathGroups,
                conditions,
                targetTokens,
                conditions.Count * 100_000 + literalLength);
        }

        /// <summary>The location to redirect this request to, or null when the rule doesn't apply.</summary>
        public string? TryApply(string path, IReadOnlyList<KeyValuePair<string, string>> query)
        {
            if (path.Length > MaxPathLength)
            {
                return null;
            }

            try
            {
                var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                var match = _pathRegex.Match(path);
                if (!match.Success)
                {
                    return null;
                }

                foreach (var (name, group) in _pathGroups)
                {
                    values[name] = match.Groups[group].Value;
                }

                foreach (var condition in _query)
                {
                    Match? found = null;
                    foreach (var pair in query)
                    {
                        if (!string.Equals(pair.Key, condition.Name, StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }

                        var valueMatch = condition.Value.Match(pair.Value);
                        if (valueMatch.Success)
                        {
                            found = valueMatch;
                            break;
                        }
                    }

                    if (found == null)
                    {
                        return null;
                    }

                    foreach (var (name, group) in condition.Groups)
                    {
                        values[name] = found.Groups[group].Value;
                    }
                }

                // "." and ".." would be resolved by the browser into a different path.
                if (values.Values.Any(v => v is "." or ".."))
                {
                    return null;
                }

                // Captured values are escaped, so whatever a visitor puts in the
                // address can never add a slash, a query or a host to the target.
                var location = new StringBuilder();
                foreach (var token in _target)
                {
                    location.Append(token.Literal ?? Uri.EscapeDataString(values[token.Name!]));
                }

                var result = location.ToString();
                return RedirectRuleText.IsSafeLocation(result) ? result : null;
            }
            catch (RegexMatchTimeoutException)
            {
                return null;
            }
        }
    }

    /// <summary>
    /// The enabled rules, compiled and ready to match requests against. Build
    /// one whenever the rules change; it never changes afterwards, so it is
    /// safe to share between requests. Rules that can't be compiled are left out.
    /// </summary>
    public sealed class RedirectRuleMatcher
    {
        public static RedirectRuleMatcher Empty { get; } = new(Array.Empty<CompiledRedirectRule>());

        private readonly IReadOnlyList<CompiledRedirectRule> _rules;

        private RedirectRuleMatcher(IReadOnlyList<CompiledRedirectRule> rules) => _rules = rules;

        public int Count => _rules.Count;

        /// <summary>Compiles the enabled rules among those given. The most specific rule wins; ties go to the older rule.</summary>
        public static RedirectRuleMatcher Create(IEnumerable<RedirectRuleModel> rules)
        {
            var compiled = new List<CompiledRedirectRule>();
            var seenSources = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var rule in rules.Where(r => r.IsEnabled).OrderBy(r => r.Id))
            {
                var item = CompiledRedirectRule.TryCompile(rule, out _);
                if (item != null && seenSources.Add(RedirectRuleText.Normalize(rule.Source)))
                {
                    compiled.Add(item);
                }
            }

            // OrderByDescending is stable, so equally specific rules stay in id order.
            return new RedirectRuleMatcher(compiled.OrderByDescending(c => c.Specificity).ToList());
        }

        /// <param name="path">The request path without any PathBase, as ASP.NET Core gives it.</param>
        /// <param name="rawQuery">The raw query string, with or without the "?".</param>
        public RedirectMatch? Match(string path, string? rawQuery)
        {
            if (_rules.Count == 0 || string.IsNullOrEmpty(path))
            {
                return null;
            }

            var query = RedirectRuleText.ParseQuery(rawQuery);
            foreach (var rule in _rules)
            {
                var location = rule.TryApply(path, query);
                if (location != null)
                {
                    return new RedirectMatch(rule.Rule, location);
                }
            }

            return null;
        }
    }
}
