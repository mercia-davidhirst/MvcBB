namespace MvcBB.App.Services
{
    /// <summary>The "Redirects" section of the App's configuration: the admin-managed URL redirects.</summary>
    public sealed class RedirectOptions
    {
        public const string SectionName = "Redirects";

        /// <summary>Off, no redirect is applied (the rules can still be edited in Admin > Redirects).</summary>
        public bool Enabled { get; set; } = true;

        /// <summary>
        /// How long the rules are reused before being fetched from the API
        /// again (1 to 1440 minutes). Editing a rule in this App refreshes them
        /// straight away; this only matters for changes made elsewhere, such as
        /// by another App instance or directly in the database.
        /// </summary>
        public int CacheMinutes { get; set; } = 5;

        /// <summary>Count how often each redirect is used, shown in Admin > Redirects.</summary>
        public bool RecordHits { get; set; } = true;

        /// <summary>How often counted hits are reported to the API (10 to 3600 seconds).</summary>
        public int HitReportSeconds { get; set; } = 60;

        public TimeSpan EffectiveCacheDuration => TimeSpan.FromMinutes(Math.Clamp(CacheMinutes, 1, 24 * 60));

        public TimeSpan EffectiveHitReportInterval => TimeSpan.FromSeconds(Math.Clamp(HitReportSeconds, 10, 3600));
    }
}
