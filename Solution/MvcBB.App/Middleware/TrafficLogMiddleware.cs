using System.Diagnostics;
using MvcBB.App.Services;

namespace MvcBB.App.Middleware;

/// <summary>
/// Notes every request and how it was answered in <see cref="TrafficLog"/>, for
/// the admin Traffic page. Runs straight after authentication, so signed-in
/// members are known and requests turned away by authorization are listed too,
/// and outside the error handling, so the status is the one actually sent.
/// Static files never reach it. It only records; it never changes the request
/// or the response.
/// </summary>
public class TrafficLogMiddleware
{
    private readonly RequestDelegate _next;
    private readonly TrafficLog _log;

    public TrafficLogMiddleware(RequestDelegate next, TrafficLog log)
    {
        _next = next;
        _log = log;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        if (!_log.Enabled)
        {
            await _next(context);
            return;
        }

        var startedUtc = DateTime.UtcNow;
        var timer = Stopwatch.StartNew();

        // Read the request before anything further on can rewrite it.
        var entry = TryDescribe(context, startedUtc);
        var failed = true;
        try
        {
            await _next(context);
            failed = false;
        }
        finally
        {
            if (entry != null)
            {
                TryAdd(context, entry, failed, (int)timer.ElapsedMilliseconds);
            }
        }
    }

    private static TrafficEntry? TryDescribe(HttpContext context, DateTime startedUtc)
    {
        try
        {
            var request = context.Request;
            var visitor = VisitorIdentity.From(context);
            var address = context.Connection.RemoteIpAddress;
            if (address is { IsIPv4MappedToIPv6: true })
            {
                address = address.MapToIPv4();
            }

            return new TrafficEntry
            {
                TimeUtc = startedUtc,
                Kind = visitor.Kind,
                VisitorKey = visitor.Key,
                UserId = visitor.UserId,
                Name = visitor.Name,
                IpAddress = address?.ToString() ?? string.Empty,
                UserAgent = TrafficRedaction.Clean(request.Headers.UserAgent.ToString(), TrafficRedaction.MaxUserAgentLength),
                Method = TrafficRedaction.Clean(request.Method, 10),
                Path = TrafficRedaction.Clean(request.PathBase.Add(request.Path).Value, TrafficRedaction.MaxPathLength),
                Query = TrafficRedaction.Query(request.QueryString.Value),
                Referrer = TrafficRedaction.Referrer(request.Headers.Referer.ToString())
            };
        }
        catch
        {
            // Logging traffic must never break a page.
            return null;
        }
    }

    private void TryAdd(HttpContext context, TrafficEntry entry, bool failed, int durationMs)
    {
        try
        {
            // An exception on its way past here becomes a 500, unless the
            // response had already been sent.
            var status = failed && !context.Response.HasStarted
                ? StatusCodes.Status500InternalServerError
                : context.Response.StatusCode;

            _log.Add(entry with
            {
                StatusCode = status,
                DurationMs = durationMs,
                CountedAsOnline = context.Items.ContainsKey(OnlineVisitorMiddleware.CountedItemKey)
            }, DateTime.UtcNow);
        }
        catch
        {
            // As above.
        }
    }
}
