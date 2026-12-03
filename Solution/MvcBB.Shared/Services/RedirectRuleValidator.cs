using System.Text;
using System.Text.RegularExpressions;
using MvcBB.Shared.Models.Redirect;

namespace MvcBB.Shared.Services
{
    /// <summary>One reason a rule was refused. Field is "Source", "Target" or empty for the rule as a whole.</summary>
    public sealed record RedirectValidationError(string Field, string Message);

    /// <summary>
    /// Decides whether a redirect rule may be saved: both addresses are well
    /// formed, the target is a path on this site (never an open redirect),
    /// the source isn't already taken, and following the redirects from the
    /// rule's source never comes back round on itself.
    /// </summary>
    public static class RedirectRuleValidator
    {
        /// <summary>Redirects followed before a chain counts as too long.</summary>
        public const int MaxChain = 10;

        private static readonly Regex PlaceholderRegex = new(@"\{[^{}]*\}", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

        /// <param name="candidate">The rule to check, as entered. It is checked as if it were enabled.</param>
        /// <param name="others">Every other rule (the candidate itself must not be in it). Only the enabled ones can form a loop.</param>
        public static IReadOnlyList<RedirectValidationError> Validate(RedirectRuleModel candidate, IEnumerable<RedirectRuleModel> others)
        {
            var errors = new List<RedirectValidationError>();
            var sourceRaw = (candidate.Source ?? string.Empty).Trim();
            var targetRaw = (candidate.Target ?? string.Empty).Trim();

            if (sourceRaw.Length == 0)
            {
                errors.Add(new("Source", "Enter the old address to redirect from."));
            }
            else
            {
                CheckAddress("Source", "The source", sourceRaw, errors);
            }

            if (targetRaw.Length == 0)
            {
                errors.Add(new("Target", "Enter the new address to redirect to."));
            }
            else
            {
                CheckAddress("Target", "The target", targetRaw, errors);
            }

            if (errors.Count > 0)
            {
                return errors;
            }

            var source = RedirectRuleText.Normalize(sourceRaw);
            var target = RedirectRuleText.Normalize(targetRaw);

            if (source.Contains('#'))
            {
                errors.Add(new("Source", "The source can't contain a # fragment: browsers never send it to the site."));
            }

            var sourcePath = RedirectRuleText.Split(source).Path;
            var reserved = RedirectRuleText.ReservedPrefixes.FirstOrDefault(p => RedirectRuleText.StartsWithSegments(sourcePath, p));
            if (reserved != null)
            {
                errors.Add(new("Source", $"Redirects never apply to {reserved}, so the source can't start with it."));
            }

            // Compiling checks the placeholders: names, repeats, and that the target only uses the source's.
            var normalized = new RedirectRuleModel
            {
                Id = candidate.Id,
                Source = source,
                Target = target,
                IsPermanent = candidate.IsPermanent,
                IsEnabled = true
            };
            if (CompiledRedirectRule.TryCompile(normalized, out var compileError) == null)
            {
                errors.Add(new(compileError!.StartsWith("The target", StringComparison.Ordinal) ? "Target" : "Source", compileError));
            }

            var rules = others.ToList();
            if (rules.Any(o => string.Equals(RedirectRuleText.Normalize(o.Source), source, StringComparison.OrdinalIgnoreCase)))
            {
                errors.Add(new("Source", "Another redirect already uses this source."));
            }

            if (errors.Count > 0)
            {
                return errors;
            }

            var loop = FindLoop(normalized, rules.Where(o => o.IsEnabled));
            if (loop != null)
            {
                errors.Add(new("Target", loop));
            }

            return errors;
        }

        private static void CheckAddress(string field, string label, string raw, List<RedirectValidationError> errors)
        {
            if (raw.Length > RedirectRuleText.MaxLength)
            {
                errors.Add(new(field, $"{label} can be at most {RedirectRuleText.MaxLength} characters."));
            }

            var problem = RedirectRuleText.CheckLocalPath(raw);
            if (problem != null)
            {
                errors.Add(new(field, $"{label} {problem}"));
            }
        }

        /// <summary>
        /// Follows the redirects from the candidate's own source, filling each
        /// placeholder with "1", and reports where they run in a circle (or on
        /// for more than <see cref="MaxChain"/> steps). It tests the sample, so
        /// a loop that only some values of a placeholder cause can slip past.
        /// </summary>
        private static string? FindLoop(RedirectRuleModel candidate, IEnumerable<RedirectRuleModel> enabledOthers)
        {
            var matcher = RedirectRuleMatcher.Create(enabledOthers.Append(candidate));
            var current = Sample(candidate.Source);
            var chain = new List<string> { current };
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { current };

            for (var hop = 0; hop < MaxChain; hop++)
            {
                var (path, query) = RedirectRuleText.Split(current);
                var match = matcher.Match(path, query);
                if (match == null)
                {
                    return null;
                }

                current = match.Location;
                chain.Add(current);
                if (!seen.Add(current))
                {
                    return "This would cause a redirect loop (shown with 1 filled in for each placeholder): " + string.Join(" → ", chain) + ".";
                }
            }

            return $"This would start a chain of more than {MaxChain} redirects (shown with 1 filled in for each placeholder): " + string.Join(" → ", chain) + ".";
        }

        /// <summary>An address a rule's source would match: its placeholders filled with 1.</summary>
        private static string Sample(string source)
        {
            var sample = new StringBuilder();
            var position = 0;
            foreach (Match match in PlaceholderRegex.Matches(source))
            {
                sample.Append(source, position, match.Index - position).Append('1');
                position = match.Index + match.Length;
            }

            return sample.Append(source, position, source.Length - position).ToString();
        }
    }
}
