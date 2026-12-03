using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MvcBB.API.Filters;
using MvcBB.Shared.Interfaces;
using MvcBB.Shared.Models.Redirect;

namespace MvcBB.API.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class RedirectsController : ControllerBase
    {
        private const int MaxHitsPerRequest = 1000;

        private readonly IRedirectManagementService _redirectService;

        public RedirectsController(IRedirectManagementService redirectService)
        {
            _redirectService = redirectService;
        }

        [HttpGet]
        [Authorize(Roles = "Administrator")]
        public ActionResult<IEnumerable<RedirectRuleModel>> GetRules()
        {
            return Ok(_redirectService.GetRules());
        }

        /// <summary>The enabled rules, for the App's redirect middleware. Public: the redirects themselves are.</summary>
        [AllowAnonymous]
        [HttpGet("active")]
        public ActionResult<IEnumerable<RedirectRuleModel>> GetActiveRules()
        {
            return Ok(_redirectService.GetActiveRules());
        }

        [HttpGet("{id}")]
        [Authorize(Roles = "Administrator")]
        public ActionResult<RedirectRuleModel> GetRule(int id)
        {
            var rule = _redirectService.GetRule(id);
            if (rule == null)
            {
                return NotFound(new { message = "Redirect not found" });
            }

            return Ok(rule);
        }

        [HttpPost]
        [Authorize(Roles = "Administrator")]
        public ActionResult<RedirectRuleModel> CreateRule(RedirectRuleModel model)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }

            var result = _redirectService.AddRule(model);
            if (!result.Succeeded)
            {
                return Invalid(result);
            }

            return CreatedAtAction(nameof(GetRule), new { id = result.Rule!.Id }, result.Rule);
        }

        [HttpPut("{id}")]
        [Authorize(Roles = "Administrator")]
        public ActionResult<RedirectRuleModel> UpdateRule(int id, RedirectRuleModel model)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }

            var result = _redirectService.UpdateRule(id, model);
            if (result == null)
            {
                return NotFound(new { message = "Redirect not found" });
            }

            return result.Succeeded ? Ok(result.Rule) : Invalid(result);
        }

        [HttpPut("{id}/enabled")]
        [Authorize(Roles = "Administrator")]
        public ActionResult<RedirectRuleModel> SetEnabled(int id, [FromBody] RedirectEnabledRequest request)
        {
            var result = _redirectService.SetEnabled(id, request.IsEnabled);
            if (result == null)
            {
                return NotFound(new { message = "Redirect not found" });
            }

            return result.Succeeded ? Ok(result.Rule) : Invalid(result);
        }

        [HttpDelete("{id}")]
        [Authorize(Roles = "Administrator")]
        public IActionResult DeleteRule(int id)
        {
            if (!_redirectService.DeleteRule(id))
            {
                return NotFound(new { message = "Redirect not found" });
            }

            return NoContent();
        }

        /// <summary>
        /// Hits the App has counted since it last reported. Only the App's
        /// service token may send them (an administrator's token is refused),
        /// so the counts can't be made up from outside.
        /// </summary>
        [HttpPost("hits")]
        [Authorize(Roles = ServiceTokenReadOnlyFilter.ServiceRole)]
        [AllowServiceTokenWrite]
        public IActionResult RecordHits([FromBody] List<RedirectHitModel> hits)
        {
            if (hits.Count > MaxHitsPerRequest)
            {
                return BadRequest(new { message = $"At most {MaxHitsPerRequest} rules can be reported at once." });
            }

            _redirectService.RecordHits(hits);
            return NoContent();
        }

        // A ValidationProblemDetails body (errors keyed by field), the same as [ApiController]'s own 400s, which the App reads its messages from.
        private ActionResult Invalid(RedirectSaveResult result)
        {
            foreach (var error in result.Errors)
            {
                ModelState.AddModelError(error.Field, error.Message);
            }

            return ValidationProblem(ModelState);
        }
    }

    public class RedirectEnabledRequest
    {
        public bool IsEnabled { get; set; }
    }
}
