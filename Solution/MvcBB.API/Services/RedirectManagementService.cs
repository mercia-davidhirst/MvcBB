using MvcBB.Shared.Interfaces;
using MvcBB.Shared.Models.Redirect;
using MvcBB.Shared.Services;

namespace MvcBB.API.Services
{
    public class RedirectManagementService : IRedirectManagementService
    {
        /// <summary>Most hits one report can add to a rule, so a bad report can't wreck a count.</summary>
        public const long MaxHitsPerReport = 1_000_000;

        private readonly IRedirectRuleRepository _repository;

        public RedirectManagementService(IRedirectRuleRepository repository)
        {
            _repository = repository;
        }

        public IReadOnlyList<RedirectRuleModel> GetRules() => _repository.GetAll();

        public IReadOnlyList<RedirectRuleModel> GetActiveRules() =>
            _repository.GetEnabled()
                .Select(r => new RedirectRuleModel
                {
                    Id = r.Id,
                    Source = r.Source,
                    Target = r.Target,
                    IsPermanent = r.IsPermanent,
                    IsEnabled = true
                })
                .ToList();

        public RedirectRuleModel? GetRule(int id) => _repository.GetById(id);

        public RedirectSaveResult AddRule(RedirectRuleModel model)
        {
            var errors = RedirectRuleValidator.Validate(model, _repository.GetAll());
            if (errors.Count > 0)
            {
                return RedirectSaveResult.Fail(errors);
            }

            var rule = new RedirectRuleModel
            {
                Source = RedirectRuleText.Normalize(model.Source),
                Target = RedirectRuleText.Normalize(model.Target),
                IsPermanent = model.IsPermanent,
                IsEnabled = model.IsEnabled,
                CreatedAt = DateTime.UtcNow
            };
            return RedirectSaveResult.Ok(_repository.Add(rule));
        }

        public RedirectSaveResult? UpdateRule(int id, RedirectRuleModel model)
        {
            var existing = _repository.GetById(id);
            if (existing == null)
            {
                return null;
            }

            var errors = RedirectRuleValidator.Validate(model, _repository.GetAll().Where(r => r.Id != id));
            if (errors.Count > 0)
            {
                return RedirectSaveResult.Fail(errors);
            }

            existing.Source = RedirectRuleText.Normalize(model.Source);
            existing.Target = RedirectRuleText.Normalize(model.Target);
            existing.IsPermanent = model.IsPermanent;
            existing.IsEnabled = model.IsEnabled;
            _repository.Update(existing);
            return RedirectSaveResult.Ok(existing);
        }

        public RedirectSaveResult? SetEnabled(int id, bool isEnabled)
        {
            var existing = _repository.GetById(id);
            if (existing == null)
            {
                return null;
            }

            // Another rule may have been added since this one was switched off,
            // so switching it back on has to pass the loop check again.
            if (isEnabled)
            {
                var errors = RedirectRuleValidator.Validate(existing, _repository.GetAll().Where(r => r.Id != id));
                if (errors.Count > 0)
                {
                    return RedirectSaveResult.Fail(errors);
                }
            }

            _repository.SetEnabled(id, isEnabled);
            existing.IsEnabled = isEnabled;
            return RedirectSaveResult.Ok(existing);
        }

        public bool DeleteRule(int id)
        {
            if (_repository.GetById(id) == null)
            {
                return false;
            }

            _repository.Remove(id);
            return true;
        }

        public void RecordHits(IEnumerable<RedirectHitModel> hits)
        {
            var now = DateTime.UtcNow;
            foreach (var hit in hits)
            {
                if (hit.Count <= 0)
                {
                    continue;
                }

                // Never later than now, whatever the App's clock says.
                var last = hit.LastHitAt > now ? now : hit.LastHitAt;
                _repository.AddHits(hit.Id, Math.Min(hit.Count, MaxHitsPerReport), last);
            }
        }
    }
}
