using System.Text;

namespace MvcBB.App.Services
{
    /// <summary>
    /// Cuts request details down to what is safe and useful to keep for the
    /// admin Traffic page. Query strings can carry password reset tokens, search
    /// words, email addresses and the like, so only the values of a few harmless
    /// paging and filtering parameters are kept; every other value is hidden.
    /// </summary>
    public static class TrafficRedaction
    {
        public const string Hidden = "…";

        public const int MaxPathLength = 300;
        public const int MaxQueryLength = 200;
        public const int MaxUserAgentLength = 400;

        private const int MaxNameLength = 30;
        private const int MaxValueLength = 20;

        private static readonly HashSet<string> SafeParameters = new(StringComparer.OrdinalIgnoreCase)
        {
            "page", "id", "sort", "sortBy", "sortDirection", "tab", "range", "role", "view", "status",
            "boardId", "threadId", "postId"
        };

        /// <summary>
        /// Caps the length of a value that came from the visitor and replaces
        /// control characters.
        /// </summary>
        public static string Clean(string? value, int maxLength)
        {
            if (string.IsNullOrEmpty(value))
            {
                return string.Empty;
            }

            var cut = value.Length > maxLength;
            var text = cut ? value[..maxLength] : value;
            if (text.Any(char.IsControl))
            {
                text = new string(text.Select(c => char.IsControl(c) ? ' ' : c).ToArray());
            }

            return cut ? text + Hidden : text;
        }

        /// <summary>"?page=2&amp;token=abc" becomes "?page=2&amp;token=…".</summary>
        public static string Query(string? queryString)
        {
            if (string.IsNullOrEmpty(queryString) || queryString == "?")
            {
                return string.Empty;
            }

            var result = new StringBuilder("?");
            foreach (var part in queryString.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
            {
                if (result.Length > 1)
                {
                    result.Append('&');
                }

                var equals = part.IndexOf('=');
                if (equals < 0)
                {
                    // No name to go by: the whole thing could be a secret.
                    result.Append(SafeParameters.Contains(part) ? part : Hidden);
                }
                else
                {
                    var name = part[..equals];
                    var value = part[(equals + 1)..];
                    var safe = SafeParameters.Contains(name)
                        && value.Length <= MaxValueLength
                        && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

                    result.Append(name.Length > MaxNameLength ? Hidden : name)
                        .Append('=')
                        .Append(safe || value.Length == 0 ? value : Hidden);
                }

                if (result.Length > MaxQueryLength)
                {
                    break;
                }
            }

            return Clean(result.ToString(), MaxQueryLength);
        }

        /// <summary>
        /// The Referer header without any user name, fragment or query values
        /// (the referring page may be this site's own password reset page).
        /// </summary>
        public static string Referrer(string? referrer)
        {
            if (string.IsNullOrWhiteSpace(referrer))
            {
                return string.Empty;
            }

            if (!Uri.TryCreate(referrer.Trim(), UriKind.Absolute, out var uri) || string.IsNullOrEmpty(uri.Host))
            {
                return "(unreadable)";
            }

            var address = uri.GetComponents(UriComponents.SchemeAndServer | UriComponents.Path, UriFormat.UriEscaped);
            return Clean(address, MaxPathLength) + Query(uri.Query);
        }
    }
}
