using MvcBB.Shared.Models.Redirect;
using MvcBB.Shared.Services;

namespace MvcBB.Shared.Interfaces
{
    /// <summary>The outcome of changing a rule: the saved rule, or why it was refused.</summary>
    public sealed record RedirectSaveResult(RedirectRuleModel? Rule, IReadOnlyList<RedirectValidationError> Errors)
    {
        public bool Succeeded => Errors.Count == 0;
        public static RedirectSaveResult Ok(RedirectRuleModel rule) => new(rule, Array.Empty<RedirectValidationError>());
        public static RedirectSaveResult Fail(IReadOnlyList<RedirectValidationError> errors) => new(null, errors);
    }

    public interface IRedirectManagementService
    {
        IReadOnlyList<RedirectRuleModel> GetRules();

        /// <summary>The enabled rules, without hit figures - what the App's redirect middleware needs.</summary>
        IReadOnlyList<RedirectRuleModel> GetActiveRules();

        RedirectRuleModel? GetRule(int id);

        /// <summary>Validates (format, open redirects, duplicates, loops) and adds the rule.</summary>
        RedirectSaveResult AddRule(RedirectRuleModel model);

        /// <summary>Validates and updates a rule; null when there is no such rule.</summary>
        RedirectSaveResult? UpdateRule(int id, RedirectRuleModel model);

        /// <summary>Enables or disables a rule. Enabling checks for loops again; null when there is no such rule.</summary>
        RedirectSaveResult? SetEnabled(int id, bool isEnabled);

        bool DeleteRule(int id);

        void RecordHits(IEnumerable<RedirectHitModel> hits);
    }
}
