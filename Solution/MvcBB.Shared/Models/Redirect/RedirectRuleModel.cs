using System.ComponentModel.DataAnnotations;

namespace MvcBB.Shared.Models.Redirect
{
    /// <summary>
    /// One admin-managed URL redirect: requests for <see cref="Source"/> are
    /// answered with a redirect to <see cref="Target"/>. Both are paths on
    /// this site; the source may carry a query string, and {name}
    /// placeholders in the source are filled into the target.
    /// </summary>
    public class RedirectRuleModel
    {
        public int Id { get; set; }

        [Required]
        [StringLength(500)]
        [Display(Name = "Old address (source)")]
        public string Source { get; set; } = string.Empty;

        [Required]
        [StringLength(500)]
        [Display(Name = "New address (target)")]
        public string Target { get; set; } = string.Empty;

        /// <summary>True for a permanent (301) redirect, false for a temporary (302) one.</summary>
        [Display(Name = "Permanent (301)")]
        public bool IsPermanent { get; set; } = true;

        [Display(Name = "Enabled")]
        public bool IsEnabled { get; set; } = true;

        [Display(Name = "Hits")]
        public long HitCount { get; set; }

        [Display(Name = "Last hit")]
        public DateTime? LastHitAt { get; set; }

        public DateTime CreatedAt { get; set; }
    }

    /// <summary>Hits on one rule since the App last reported, sent by the App to the API.</summary>
    public class RedirectHitModel
    {
        public int Id { get; set; }
        public long Count { get; set; }
        public DateTime LastHitAt { get; set; }
    }
}
