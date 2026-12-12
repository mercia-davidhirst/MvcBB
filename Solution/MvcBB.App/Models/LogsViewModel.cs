using MvcBB.Shared.Models.Logging;

namespace MvcBB.App.Models
{
    public class LogsViewModel
    {
        /// <summary>The level being shown (Warning, Error or Critical), or empty for all.</summary>
        public string Level { get; set; } = string.Empty;

        public AppLogPage Page { get; set; } = new();

        /// <summary>Set when the log couldn't be read from the API.</summary>
        public string? LoadError { get; set; }
    }
}
