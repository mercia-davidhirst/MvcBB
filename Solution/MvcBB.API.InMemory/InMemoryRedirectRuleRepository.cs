using MvcBB.Shared.Interfaces;
using MvcBB.Shared.Models.Redirect;

namespace MvcBB.API.InMemory
{
    public class InMemoryRedirectRuleRepository : IRedirectRuleRepository
    {
        private readonly InMemoryStore _store;
        private readonly object _gate = new();

        public InMemoryRedirectRuleRepository(InMemoryStore store)
        {
            _store = store;
        }

        public IReadOnlyList<RedirectRuleModel> GetAll()
        {
            lock (_gate)
            {
                return _store.Redirects.OrderBy(r => r.Id).Select(Copy).ToList();
            }
        }

        public IReadOnlyList<RedirectRuleModel> GetEnabled()
        {
            lock (_gate)
            {
                return _store.Redirects.Where(r => r.IsEnabled).OrderBy(r => r.Id).Select(Copy).ToList();
            }
        }

        public RedirectRuleModel? GetById(int id)
        {
            lock (_gate)
            {
                var rule = _store.Redirects.FirstOrDefault(r => r.Id == id);
                return rule == null ? null : Copy(rule);
            }
        }

        public RedirectRuleModel Add(RedirectRuleModel rule)
        {
            lock (_gate)
            {
                var added = Copy(rule);
                added.Id = _store.Redirects.Count == 0 ? 1 : _store.Redirects.Max(r => r.Id) + 1;
                added.HitCount = 0;
                added.LastHitAt = null;
                _store.Redirects.Add(added);
                return Copy(added);
            }
        }

        public void Update(RedirectRuleModel rule)
        {
            lock (_gate)
            {
                var existing = _store.Redirects.FirstOrDefault(r => r.Id == rule.Id);
                if (existing == null)
                {
                    return;
                }

                existing.Source = rule.Source;
                existing.Target = rule.Target;
                existing.IsPermanent = rule.IsPermanent;
                existing.IsEnabled = rule.IsEnabled;
            }
        }

        public void Remove(int id)
        {
            lock (_gate)
            {
                _store.Redirects.RemoveAll(r => r.Id == id);
            }
        }

        public void SetEnabled(int id, bool isEnabled)
        {
            lock (_gate)
            {
                var existing = _store.Redirects.FirstOrDefault(r => r.Id == id);
                if (existing != null)
                {
                    existing.IsEnabled = isEnabled;
                }
            }
        }

        public void AddHits(int id, long count, DateTime lastHitAt)
        {
            lock (_gate)
            {
                var existing = _store.Redirects.FirstOrDefault(r => r.Id == id);
                if (existing == null)
                {
                    return;
                }

                existing.HitCount += count;
                if (existing.LastHitAt == null || existing.LastHitAt < lastHitAt)
                {
                    existing.LastHitAt = lastHitAt;
                }
            }
        }

        private static RedirectRuleModel Copy(RedirectRuleModel rule) => new()
        {
            Id = rule.Id,
            Source = rule.Source,
            Target = rule.Target,
            IsPermanent = rule.IsPermanent,
            IsEnabled = rule.IsEnabled,
            HitCount = rule.HitCount,
            LastHitAt = rule.LastHitAt,
            CreatedAt = rule.CreatedAt
        };
    }
}
