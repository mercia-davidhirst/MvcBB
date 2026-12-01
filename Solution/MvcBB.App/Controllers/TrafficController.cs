using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MvcBB.App.Interfaces;
using MvcBB.App.Models;
using MvcBB.App.Services;
using MvcBB.Shared.Models.Settings;

namespace MvcBB.App.Controllers
{
    /// <summary>The admin Traffic page: recent requests, who made them and how they were answered.</summary>
    [Authorize(Policy = "RequireAdmin")]
    public class TrafficController : Controller
    {
        private readonly TrafficLog _log;
        private readonly OnlineVisitorTracker _tracker;
        private readonly ISettingsService _settingsService;

        public TrafficController(TrafficLog log, OnlineVisitorTracker tracker, ISettingsService settingsService)
        {
            _log = log;
            _tracker = tracker;
            _settingsService = settingsService;
        }

        // Personal data: keep it out of browser and proxy caches.
        [HttpGet]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public async Task<IActionResult> Index(TrafficFilter filter)
        {
            DisplaySettings settings;
            try
            {
                settings = await _settingsService.GetDisplaySettingsAsync();
            }
            catch (Exception)
            {
                // The log is the App's own, so it can be shown without the API.
                settings = new DisplaySettings();
            }

            return View(TrafficReport.Build(_log, _tracker, filter, settings.OnlineWindowMinutes, DateTime.UtcNow));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Clear()
        {
            _log.Clear();
            TempData["Success"] = "Traffic log cleared.";
            return RedirectToAction(nameof(Index));
        }
    }
}
