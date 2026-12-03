using MvcBB.Shared.Models.Redirect;

namespace MvcBB.Shared.Interfaces
{
    public interface IRedirectRuleRepository
    {
        IReadOnlyList<RedirectRuleModel> GetAll();

        /// <summary>Only the enabled rules - what the App's redirect middleware applies.</summary>
        IReadOnlyList<RedirectRuleModel> GetEnabled();

        RedirectRuleModel? GetById(int id);
        RedirectRuleModel Add(RedirectRuleModel rule);

        /// <summary>Updates the source, target, type and enabled flag; the hit count is left alone.</summary>
        void Update(RedirectRuleModel rule);

        void Remove(int id);
        void SetEnabled(int id, bool isEnabled);

        /// <summary>Adds to a rule's hit count and moves its last hit forward (never back).</summary>
        void AddHits(int id, long count, DateTime lastHitAt);
    }
}
