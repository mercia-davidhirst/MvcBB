using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MvcBB.App.Exceptions;
using MvcBB.App.Extensions;
using MvcBB.App.Interfaces;
using MvcBB.Shared.Models.Redirect;

namespace MvcBB.App.Controllers
{
    /// <summary>The admin Redirects page: send old addresses to their new pages.</summary>
    [Authorize(Policy = "RequireAdmin")]
    public class RedirectsController : Controller
    {
        private readonly IRedirectRuleService _redirects;

        public RedirectsController(IRedirectRuleService redirects)
        {
            _redirects = redirects;
        }

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            try
            {
                return View(await _redirects.GetRulesAsync());
            }
            catch (SessionExpiredException)
            {
                return await this.RedirectToSessionExpired();
            }
            catch (Exception)
            {
                TempData["Error"] = "Failed to load the redirects.";
                return View(Array.Empty<RedirectRuleModel>());
            }
        }

        [HttpGet]
        public IActionResult Create() => View(new RedirectRuleModel());

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(RedirectRuleModel model)
        {
            if (!ModelState.IsValid)
            {
                return View(model);
            }

            try
            {
                await _redirects.AddRuleAsync(model);
                TempData["Success"] = "Redirect added.";
                return RedirectToAction(nameof(Index));
            }
            catch (SessionExpiredException)
            {
                return await this.RedirectToSessionExpired();
            }
            catch (ServiceException ex)
            {
                ModelState.AddModelError("", ex.Message);
                return View(model);
            }
            catch (Exception)
            {
                ModelState.AddModelError("", "Failed to add the redirect. Please try again.");
                return View(model);
            }
        }

        [HttpGet]
        public async Task<IActionResult> Edit(int id)
        {
            try
            {
                var rule = await _redirects.GetRuleAsync(id);
                return rule == null ? NotFound() : View(rule);
            }
            catch (SessionExpiredException)
            {
                return await this.RedirectToSessionExpired();
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, RedirectRuleModel model)
        {
            model.Id = id;
            if (!ModelState.IsValid)
            {
                return View(model);
            }

            try
            {
                await _redirects.UpdateRuleAsync(id, model);
                TempData["Success"] = "Redirect updated.";
                return RedirectToAction(nameof(Index));
            }
            catch (SessionExpiredException)
            {
                return await this.RedirectToSessionExpired();
            }
            catch (ServiceException ex)
            {
                ModelState.AddModelError("", ex.Message);
                return View(model);
            }
            catch (Exception)
            {
                ModelState.AddModelError("", "Failed to update the redirect. Please try again.");
                return View(model);
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SetEnabled(int id, bool isEnabled)
        {
            try
            {
                await _redirects.SetEnabledAsync(id, isEnabled);
                TempData["Success"] = isEnabled ? "Redirect enabled." : "Redirect disabled.";
            }
            catch (SessionExpiredException)
            {
                return await this.RedirectToSessionExpired();
            }
            catch (ServiceException ex)
            {
                TempData["Error"] = ex.Message;
            }
            catch (Exception)
            {
                TempData["Error"] = "Failed to change the redirect.";
            }

            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Delete(int id)
        {
            try
            {
                await _redirects.DeleteRuleAsync(id);
                TempData["Success"] = "Redirect deleted.";
            }
            catch (SessionExpiredException)
            {
                return await this.RedirectToSessionExpired();
            }
            catch (ServiceException ex)
            {
                TempData["Error"] = ex.Message;
            }
            catch (Exception)
            {
                TempData["Error"] = "Failed to delete the redirect.";
            }

            return RedirectToAction(nameof(Index));
        }
    }
}
