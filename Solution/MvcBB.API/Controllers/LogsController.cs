using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MvcBB.API.Filters;
using MvcBB.Shared.Interfaces;
using MvcBB.Shared.Models.Logging;

namespace MvcBB.API.Controllers
{
    /// <summary>
    /// The App's reported warnings and errors (Admin &gt; Logs): the App sends
    /// them in with its service token, administrators read and clear them.
    /// </summary>
    [ApiController]
    [Route("api/[controller]")]
    public class LogsController : ControllerBase
    {
        public const int MaxEntriesPerRequest = 100;
        public const int MaxPageSize = 200;

        private readonly IAppLogRepository _repository;
        private readonly TimeProvider _timeProvider;

        public LogsController(IAppLogRepository repository, TimeProvider timeProvider)
        {
            _repository = repository;
            _timeProvider = timeProvider;
        }

        /// <summary>
        /// Entries the App has queued up. Only the App's service token may send
        /// them (an administrator's token is refused), so the log can't be
        /// filled with made-up entries from outside.
        /// </summary>
        [HttpPost]
        [Authorize(Roles = ServiceTokenReadOnlyFilter.ServiceRole)]
        [AllowServiceTokenWrite]
        public IActionResult Add([FromBody] List<AppLogEntry> entries)
        {
            if (entries == null || entries.Count == 0)
            {
                return BadRequest(new { message = "No log entries were sent." });
            }

            if (entries.Count > MaxEntriesPerRequest)
            {
                return BadRequest(new { message = $"At most {MaxEntriesPerRequest} entries can be sent at once." });
            }

            var now = _timeProvider.GetUtcNow().UtcDateTime;
            foreach (var entry in entries)
            {
                _repository.Add(entry.Normalize(now));
            }

            return NoContent();
        }

        [HttpGet]
        [Authorize(Roles = "Administrator")]
        public ActionResult<AppLogPage> GetPage([FromQuery] string? level = null, [FromQuery] int page = 1, [FromQuery] int pageSize = 50)
        {
            // Only a known level filters; anything else shows everything.
            var knownLevel = AppLogEntry.Levels.FirstOrDefault(l => string.Equals(l, level, StringComparison.OrdinalIgnoreCase));
            return Ok(_repository.GetPage(knownLevel, Math.Max(1, page), Math.Clamp(pageSize, 1, MaxPageSize)));
        }

        [HttpDelete]
        [Authorize(Roles = "Administrator")]
        public IActionResult Clear()
        {
            _repository.Clear();
            return NoContent();
        }
    }
}
