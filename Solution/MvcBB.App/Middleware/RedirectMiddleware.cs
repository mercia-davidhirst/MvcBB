using Microsoft.Extensions.Options;
using MvcBB.App.Services;
using MvcBB.Shared.Services;

namespace MvcBB.App.Middleware;

/// <summary>
/// Applies the admin-managed redirects (Admin > Redirects). It runs ahead of
/// authorization and the pages themselves, so a legacy address is answered
/// with its 301 or 302 instead of reaching routing and ending as a 404,
/// and after the static files, so a file that really exists is never
/// redirected. Only GET and HEAD requests are redirected, never the admin and
/// sign-in pages (see <see cref="RedirectRuleText.ReservedPrefixes"/>), and a
/// failure in here never breaks the request: it carries on to the page.
/// </summary>
public class RedirectMiddleware
{
    private readonly RequestDelegate _next;
    private readonly RedirectRuleCache _cache;
    private readonly RedirectHitCounter _hits;
    private readonly RedirectOptions _options;
    private readonly ILogger<RedirectMiddleware> _logger;

    public RedirectMiddleware(RequestDelegate next, RedirectRuleCache cache, RedirectHitCounter hits,
        IOptions<RedirectOptions> options, ILogger<RedirectMiddleware> logger)
    {
        _next = next;
        _cache = cache;
        _hits = hits;
        _options = options.Value;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var request = context.Request;
        var path = request.Path.Value;
        if (!_options.Enabled
            || string.IsNullOrEmpty(path)
            || !(HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method))
            || RedirectRuleText.IsReservedPath(path))
        {
            await _next(context);
            return;
        }

        RedirectMatch? match = null;
        try
        {
            var matcher = await _cache.GetMatcherAsync(context.RequestAborted);
            match = matcher.Match(path, request.QueryString.Value);
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            return;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Checking the redirect rules failed; carrying on without redirecting.");
        }

        // A rule that would send the request to where it already is never ends well.
        if (match == null || IsSameAddress(match.Location, path, request.QueryString.Value))
        {
            await _next(context);
            return;
        }

        _hits.Record(match.Rule.Id, DateTime.UtcNow);
        context.Response.StatusCode = match.Rule.IsPermanent
            ? StatusCodes.Status301MovedPermanently
            : StatusCodes.Status302Found;
        context.Response.Headers.Location = request.PathBase.Value + match.Location;
    }

    private static bool IsSameAddress(string location, string path, string? query) =>
        string.Equals(location, path + query, StringComparison.OrdinalIgnoreCase);
}
