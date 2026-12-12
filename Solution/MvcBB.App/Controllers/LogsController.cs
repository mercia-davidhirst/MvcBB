using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MvcBB.App.Exceptions;
using MvcBB.App.Extensions;
using MvcBB.App.Interfaces;
using MvcBB.App.Models;
using MvcBB.Shared.Models.Logging;

namespace MvcBB.App.Controllers
{
    /// <summary>
    /// Admin &gt; Logs: the warnings and errors the App has reported, kept in the
    /// database by the API, so they can be read without access to the server's
    /// console or files.
    /// </summary>
    [Authorize(Policy = "RequireAdmin")]
    public class LogsController : Controller
    {
        public const int PageSize = 50;

        private readonly IAppLogService _logService;

        public LogsController(IAppLogService logService)
        {
            _logService = logService;
        }

        // Messages and stack traces can name paths and members: keep them out of caches.
        [HttpGet]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public async Task<IActionResult> Index(string? level = null, int page = 1)
        {
            var knownLevel = AppLogEntry.Levels.FirstOrDefault(l => string.Equals(l, level, StringComparison.OrdinalIgnoreCase)) ?? string.Empty;
            var model = new LogsViewModel { Level = knownLevel };

            try
            {
                model.Page = await _logService.GetPageAsync(knownLevel, Math.Max(1, page), PageSize);
            }
            catch (SessionExpiredException)
            {
                return await this.RedirectToSessionExpired();
            }
            catch (Exception)
            {
                model.LoadError = "The log couldn't be read from the API. Check that the API is running and its database is up to date.";
            }

            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Clear()
        {
            try
            {
                await _logService.ClearAsync();
                TempData["Success"] = "Log cleared.";
            }
            catch (SessionExpiredException)
            {
                return await this.RedirectToSessionExpired();
            }
            catch (Exception)
            {
                TempData["Error"] = "The log couldn't be cleared. Please try again.";
            }

            return RedirectToAction(nameof(Index));
        }
    }
}
