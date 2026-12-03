using MvcBB.Shared.Models.Redirect;

namespace MvcBB.App.Interfaces
{
    /// <summary>
    /// The redirect rules as the admin pages manage them. Every change that
    /// succeeds also refreshes the rules the redirect middleware holds in
    /// memory. A change the API refuses (a bad address, an open redirect, a
    /// loop, a duplicate) throws a ServiceException with the reason.
    /// </summary>
    public interface IRedirectRuleService
    {
        Task<IReadOnlyList<RedirectRuleModel>> GetRulesAsync();
        Task<RedirectRuleModel?> GetRuleAsync(int id);
        Task AddRuleAsync(RedirectRuleModel model);
        Task UpdateRuleAsync(int id, RedirectRuleModel model);
        Task SetEnabledAsync(int id, bool isEnabled);
        Task DeleteRuleAsync(int id);
    }
}
